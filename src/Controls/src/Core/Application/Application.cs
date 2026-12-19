using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents the main application class that provides lifecycle management, resources, and theming.
	/// </summary>
	[ElementHandler(typeof(ApplicationHandler))]
	public partial class Application : Element, IResourcesProvider, IApplicationController, IElementConfiguration<Application>, IVisualTreeElement, IApplication
	{
		readonly WeakEventManager _weakEventManager = new WeakEventManager();
		readonly Lazy<PlatformConfigurationRegistry<Application>> _platformConfigurationRegistry;

#pragma warning disable CS0612 // Type or member is obsolete
		readonly Lazy<IResourceDictionary?> _systemResources;
#pragma warning restore CS0612 // Type or member is obsolete

		IAppIndexingProvider? _appIndexProvider;
		bool _isStarted;

		static readonly SemaphoreSlim SaveSemaphore = new SemaphoreSlim(1, 1);

		/// <summary>
		/// Initializes a new instance of the <see cref="Application"/> class.
		/// </summary>
		public Application() : this(true)
		{
		}

		internal Application(bool setCurrentApplication)
		{
			if (setCurrentApplication)
				SetCurrentApplication(this);

			_systemResources = new Lazy<IResourceDictionary?>(() =>
			{
				// Precompiled libraries can still register the old interface. Look it up first
				// so their provider keeps precedence over the built-in platform provider.
#pragma warning disable CS0612 // Binary compatibility bridge
				var legacyProvider = GetLegacySystemResourcesProvider();
#pragma warning restore CS0612
				var systemResources = SelectSystemResources(legacyProvider,
					static () => DependencyService.Get<IPlatformSystemResourcesProvider>());
				if (systemResources is not null)
				{
					systemResources.ValuesChanged += OnParentResourcesChanged;
					if (systemResources is ResourceDictionary dictionary)
						dictionary.ValuesRemoved += OnParentResourcesChanged;
				}
				return systemResources;
			});

			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<Application>>(() => new PlatformConfigurationRegistry<Application>(this));

			_platformAppTheme = AppInfo.RequestedTheme;
			_lastAppTheme = _platformAppTheme;
		}

		[Obsolete]
		static (bool Found, IResourceDictionary? Resources) GetLegacySystemResourcesProvider()
		{
			var provider = DependencyService.Get<ISystemResourcesProvider>();
			return (provider is not null, provider?.GetSystemResources());
		}

		[Obsolete]
		static Type? GetLegacySystemResourcesProviderType() =>
			DependencyService.GetImplementationType<ISystemResourcesProvider>();

		internal static IResourceDictionary? SelectSystemResources(
			(bool Found, IResourceDictionary? Resources) legacyProvider,
			Func<IPlatformSystemResourcesProvider?> getPlatformProvider) =>
			legacyProvider.Found ? legacyProvider.Resources : getPlatformProvider()?.GetSystemResources();

		/// <summary>
		/// Terminates the application.
		/// </summary>
		public void Quit()
		{
			Handler?.Invoke(ApplicationHandler.TerminateCommandKey);
		}

		/// <summary>
		/// Gets the <see cref="IAppLinks"/> for deep linking and app indexing.
		/// </summary>
		public IAppLinks AppLinks
		{
			get
			{
				if (_appIndexProvider == null)
					throw new ArgumentException("No IAppIndexingProvider was provided");
				if (_appIndexProvider.AppLinks == null)
					throw new ArgumentException("No AppLinks implementation was found, if in Android make sure you installed the Microsoft.Maui.Controls.AppLinks");
				return _appIndexProvider.AppLinks;
			}
		}

		/// <summary>
		/// Sets the current application instance.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static void SetCurrentApplication(Application value) => Current = value;

		/// <summary>
		/// Gets or sets the current application instance.
		/// </summary>
		public static Application? Current { get; set; }

		Page? _singleWindowMainPage;

		/// <summary>
		/// Gets or sets the root page of the application.
		/// </summary>
		public Page? MainPage
		{
			[Obsolete("This property has been deprecated. For single-window applications, use Windows[0].Page. For multi-window applications, identify and use the appropriate Window object to access the desired Page. Additionally, each element features a Window property, accessible when it's part of the current window.")]
			get
			{
				if (Windows.Count == 0)
					return _singleWindowMainPage;

				return Windows[0].Page;
			}
			[Obsolete("This property is deprecated. Initialize your application by overriding Application.CreateWindow rather than setting MainPage. To modify the root page in an active application, use Windows[0].Page for applications with a single window. For applications with multiple windows, use Application.Windows to identify and update the root page on the correct window.  Additionally, each element features a Window property, accessible when it's part of the current window.")]
			set
			{
				if (MainPage == value)
					return;

				OnPropertyChanging();

				if (MainPage is not null)
				{
					((IElementDefinition)this).RemoveResourcesChangedListener(MainPage.OnParentResourcesChanged);
				}

				_singleWindowMainPage = value;

				if (value is not null)
				{
					value.OnParentResourcesChanged(this.GetMergedResources());
					AddResourceScopeChangedListener(value.OnParentResourcesChanged, includeRemovals: true);
				}

				if (Windows.Count == 1)
				{
					Windows[0].Page = value;
				}

				OnPropertyChanged();
			}
		}

		/// <summary>
		/// Gets the navigation proxy for this application.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public NavigationProxy? NavigationProxy { get; private set; }

		internal IResourceDictionary? SystemResources => _systemResources.Value;

		internal IResourceDictionary? SystemResourcesIfCreated => _systemResources.IsValueCreated ? _systemResources.Value : null;

		/// <summary>
		/// Gets the system resources when they exist or may define keys other than the <c>Device.Styles</c> keys;
		/// otherwise <see langword="null"/>, and only the <c>Device.Styles</c> keys can be reached.
		/// </summary>
		internal IResourceDictionary? SystemResourcesIfKeysUnknown =>
			_systemResources.IsValueCreated || HasCustomSystemResources() ? _systemResources.Value : null;

		/// <summary>
		/// Gets the system resources when they may contain <paramref name="key"/>, without creating them for
		/// other keys when the provider is known to define only the <c>Device.Styles</c> keys.
		/// </summary>
		internal bool TryGetSystemResources(string key, [NotNullWhen(true)] out IResourceDictionary? systemResources)
		{
			systemResources = _systemResources.IsValueCreated || IsSystemStyleKey(key) || HasCustomSystemResources()
				? _systemResources.Value : null;
			return systemResources is not null;
		}

		static bool HasCustomSystemResources()
		{
#pragma warning disable CS0612 // Binary compatibility bridge
			var type = GetLegacySystemResourcesProviderType() ?? DependencyService.GetImplementationType<IPlatformSystemResourcesProvider>();
#pragma warning restore CS0612
			return type is not null && !typeof(IDeviceStylesResourcesProvider).IsAssignableFrom(type);
		}

		internal static readonly string[] SystemStyleKeys =
		[
			"TitleStyle",
			"SubtitleStyle",
			"BodyStyle",
			"ListItemTextStyle",
			"ListItemDetailTextStyle",
			"CaptionStyle",
		];

		static bool IsSystemStyleKey(string key) => Array.IndexOf(SystemStyleKeys, key) >= 0;

		/// <summary>
		/// Sets the provider for app indexing and deep linking.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SetAppIndexingProvider(IAppIndexingProvider provider)
		{
			_appIndexProvider = provider;
		}

		ResourceDictionary? _resources;
		bool IResourcesProvider.IsResourcesCreated => _resources != null;

		/// <summary>
		/// Gets or sets the resource dictionary for this application.
		/// </summary>
		public ResourceDictionary Resources
		{
			get
			{
				if (_resources != null)
					return _resources;

				_resources = new ResourceDictionary();
				((IResourceDictionary)_resources).ValuesChanged += OnResourcesChanged;
				_resources.ValuesRemoved += OnResourcesChanged;
				return _resources;
			}
			set
			{
				if (_resources == value)
					return;
				OnPropertyChanging();
				var oldResources = _resources;
				if (_resources != null)
				{
					((IResourceDictionary)_resources).ValuesChanged -= OnResourcesChanged;
					_resources.ValuesRemoved -= OnResourcesChanged;
				}
				_resources = value;
				if (_resources != null)
				{
					((IResourceDictionary)_resources).ValuesChanged += OnResourcesChanged;
					_resources.ValuesRemoved += OnResourcesChanged;
				}
				OnResourcesReplaced(oldResources, value);
				OnPropertyChanged();
			}
		}

		/// <summary>
		/// Gets or sets the user's preferred app theme, overriding the platform theme.
		/// </summary>
		public AppTheme UserAppTheme
		{
			get => _userAppTheme;
			set
			{
				if (_userAppTheme == value)
					return;

				_userAppTheme = value;

				TriggerThemeChangedActual();
			}
		}

		public AppTheme PlatformAppTheme
		{
			get => _platformAppTheme;
			private set
			{
				if (_platformAppTheme == value)
					return;

				_platformAppTheme = value;

				TriggerThemeChangedActual();
			}
		}

		/// <summary>
		/// Gets the current theme, returning <see cref="UserAppTheme"/> if set, otherwise <see cref="PlatformAppTheme"/>.
		/// </summary>
		public AppTheme RequestedTheme =>
			UserAppTheme != AppTheme.Unspecified
				? UserAppTheme
				: PlatformAppTheme;

		static Color? _accentColor;
		public static Color? AccentColor
		{
			get => _accentColor ??= GetAccentColor();
			set => _accentColor = value;
		}


		static Color? GetAccentColor()
		{
#if WINDOWS
			if (UI.Xaml.Application.Current.Resources.TryGetValue("SystemColorControlAccentBrush", out object accent) &&
				accent is UI.Xaml.Media.SolidColorBrush scb)
			{
				return scb.ToColor();
			}

			return null;
#elif ANDROID
			var context = (Current?.Windows?.Count > 0 && Current.Windows[0].MauiContext is not null) ? Current.Windows[0].MauiContext.Context : Current?.FindMauiContext()?.Context;
			if (context is not null)
				return context?.GetAccentColor();

			return null;
#elif IOS
			return ColorExtensions.AccentColor.ToColor();
#else
			return Color.FromRgba(50, 79, 133, 255);
#endif
		}

		public event EventHandler<AppThemeChangedEventArgs> RequestedThemeChanged
		{
			add => _weakEventManager.AddEventHandler(value);
			remove => _weakEventManager.RemoveEventHandler(value);
		}

		bool _themeChangedFiring;
		AppTheme? _cssMediaEvaluationTheme;
		AppTheme _platformAppTheme = AppTheme.Unspecified;
		AppTheme _lastAppTheme = AppTheme.Unspecified;
		AppTheme _userAppTheme = AppTheme.Unspecified;

		void TriggerThemeChangedActual()
		{
			var newTheme = RequestedTheme;

			if (_themeChangedFiring)
			{
				// A walk may observe an intermediate theme even if a later callback restores the original.
				if (_cssMediaEvaluationTheme is { } cssTheme && newTheme != cssTheme)
					_cssMediaEvaluationTheme = null;
				return;
			}

			// Ignore duplicate platform notifications (iOS can send more than one).
			if (newTheme == _lastAppTheme)
				return;

			try
			{
				_themeChangedFiring = true;
				const int maxCssThemeReplays = 4;
				for (var replay = 0; ; replay++)
				{
					if (newTheme != _lastAppTheme)
					{
						_lastAppTheme = newTheme;

						OnPropertyChanged(nameof(UserAppTheme));
#if WINDOWS
						// Notify platform so it can apply the correct UI theme
						OnRequestedThemeChangedPlatform(newTheme);
#endif

						OnParentResourcesChanged([new KeyValuePair<string, object>(AppThemeBinding.AppThemeResource, newTheme)]);
						_weakEventManager.HandleEvent(this, new AppThemeChangedEventArgs(newTheme), nameof(RequestedThemeChanged));
					}

					_cssMediaEvaluationTheme = RequestedTheme;
					foreach (var window in _windows.ToArray())
						window.EvaluateCssMediaQueries();

					if (_cssMediaEvaluationTheme.HasValue)
						break;

					// CSS callbacks can change the theme during the walk, or oscillate on every replay.
					if (replay == maxCssThemeReplays)
					{
						Logger?.LogWarning("CSS media query callbacks repeatedly changed the requested theme.");
						break;
					}

					newTheme = RequestedTheme;
				}
			}
			finally
			{
				_cssMediaEvaluationTheme = null;
				_themeChangedFiring = false;
			}
		}

#if WINDOWS
		partial void OnRequestedThemeChangedPlatform(AppTheme newTheme);
#endif

		public event EventHandler<ModalPoppedEventArgs>? ModalPopped;

		public event EventHandler<ModalPoppingEventArgs>? ModalPopping;

		public event EventHandler<ModalPushedEventArgs>? ModalPushed;

		public event EventHandler<ModalPushingEventArgs>? ModalPushing;

		internal void NotifyOfWindowModalEvent(EventArgs eventArgs)
		{
			switch (eventArgs)
			{
				case ModalPoppedEventArgs poppedEvents:
					ModalPopped?.Invoke(this, poppedEvents);
					break;
				case ModalPoppingEventArgs poppingEvents:
					ModalPopping?.Invoke(this, poppingEvents);
					break;
				case ModalPushedEventArgs pushedEvents:
					ModalPushed?.Invoke(this, pushedEvents);
					break;
				case ModalPushingEventArgs pushingEvents:
					ModalPushing?.Invoke(this, pushingEvents);
					break;
				default:
					break;
			}
		}

		public event EventHandler<Page>? PageAppearing;

		public event EventHandler<Page>? PageDisappearing;

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Application> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		protected virtual void OnAppLinkRequestReceived(Uri uri)
		{
		}

		protected override void OnParentSet()
		{
			throw new InvalidOperationException("Setting a Parent on Application is invalid.");
		}

		protected virtual void OnResume()
		{
		}

		protected virtual void OnSleep()
		{
		}

		protected virtual void OnStart()
		{
		}

		internal static void ClearCurrent() => Current = null;

		internal static bool IsApplicationOrNull(object? element) =>
			element == null || element is IApplication;

		internal static bool IsApplicationOrWindowOrNull(object? element) =>
			element == null || element is IApplication || element is IWindow;

		internal override void OnParentResourcesChanged(IEnumerable<KeyValuePair<string, object>> values)
		{
			if (!((IResourcesProvider)this).IsResourcesCreated || Resources.Count == 0)
			{
				base.OnParentResourcesChanged(values);
				return;
			}

			var innerKeys = new HashSet<string>(StringComparer.Ordinal);
			var changedResources = new List<KeyValuePair<string, object>>();
			// Iterate keys only to avoid resolving lazy resources (issue #35500).
			foreach (string key in Resources.Keys)
				innerKeys.Add(key);
			foreach (KeyValuePair<string, object> value in values)
			{
				if (innerKeys.Add(value.Key))
					changedResources.Add(value);
			}
			OnResourcesChanged(changedResources);
		}

		/// <summary>
		/// Sends the app link request to <see cref="OnAppLinkRequestReceived"/>.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendOnAppLinkRequestReceived(Uri uri)
		{
			OnAppLinkRequestReceived(uri);
		}

		internal void SendResume()
		{
			if (Current is null)
				Current = this;

			OnResume();
		}

		internal void SendSleep()
		{
			OnSleep();
		}

		internal void SendStart()
		{
			if (_isStarted)
				return;

			_isStarted = true;
			OnStart();
		}

		internal void OnPageAppearing(Page page)
			=> PageAppearing?.Invoke(this, page);

		internal void OnPageDisappearing(Page page)
			=> PageDisappearing?.Invoke(this, page);

		protected internal virtual void CleanUp()
		{
			// Unhook everything that's referencing the main page so it can be collected
			// This only comes up if we're disposing of an embedded Forms app, and will
			// eventually go away when we fully support multiple windows
			// TODO MAUI
			//if (_mainPage != null)
			//{
			//	InternalChildren.Remove(_mainPage);
			//	_mainPage.Parent = null;
			//	_mainPage = null;
			//}

			NavigationProxy = null;
		}

		IReadOnlyList<Maui.IVisualTreeElement> IVisualTreeElement.GetVisualChildren() => this.Windows;

		internal const string MauiWindowIdKey = "__MAUI_WINDOW_ID__";

		readonly List<Window> _windows = new();
		readonly Dictionary<string, WeakReference<Window>> _requestedWindows = new(StringComparer.Ordinal);
		ILogger<Application>? _logger;

		ILogger<Application>? Logger =>
			_logger ??= Handler?.MauiContext?.CreateLogger<Application>();

		IReadOnlyList<IWindow> IApplication.Windows => _windows;

		public IReadOnlyList<Window> Windows => _windows;

		IWindow IApplication.CreateWindow(IActivationState? activationState)
		{
			Window? window = null;

			// try get the window that is pending
			if (activationState?.State?.TryGetValue(MauiWindowIdKey, out var requestedWindowId) ?? false)
			{
				if (requestedWindowId != null && _requestedWindows.TryGetValue(requestedWindowId, out var r))
				{
					if (r.TryGetTarget(out var w))
					{
						window = w;
					}
					_requestedWindows.Remove(requestedWindowId);
				}
			}

			// create a new one if there is no pending windows
			if (window == null)
			{
				window = CreateWindow(activationState);

				if (_singleWindowMainPage != null && window.Page != null && window.Page != _singleWindowMainPage)
					throw new InvalidOperationException($"Both {nameof(MainPage)} was set and {nameof(Application.CreateWindow)} was overridden to provide a page.");
			}

			// make sure it is added to the windows list
			if (!_windows.Contains(window))
				AddWindow(window);

			return window;
		}

		void IApplication.OpenWindow(IWindow window)
		{
			if (window is Window cwindow)
			{
				OpenWindow(cwindow);
			}
		}

		void IApplication.CloseWindow(IWindow window)
		{
			Handler?.Invoke(nameof(IApplication.CloseWindow), window);
		}

		void IApplication.ActivateWindow(IWindow window)
		{
			if (window is Window cwindow)
			{
				ActivateWindow(cwindow);
			}
		}

		internal void RemoveWindow(Window window)
		{
			// Do not attempt to close the "MainPage" window
			if (_singleWindowMainPage != null && window.Page == _singleWindowMainPage)
				return;

			// Window was closed, stop tracking it
			if (window is null)
				return;

			if (window is NavigableElement ne)
				ne.NavigationProxy.Inner = null;

			if (window is Element windowElement)
			{
				RemoveLogicalChild(windowElement);
			}

			_windows.Remove(window);

#if WINDOWS
			OnPlatformWindowRemoved(window);
#endif
		}

		public virtual void OpenWindow(Window window)
		{
			var id = Guid.NewGuid().ToString("n");
			_requestedWindows.Add(id, new WeakReference<Window>(window));

			var state = new PersistedState
			{
				[MauiWindowIdKey] = id
			};

			Handler?.Invoke(nameof(IApplication.OpenWindow), new OpenWindowRequest(State: state));
		}

		public virtual void CloseWindow(Window window)
		{
			Handler?.Invoke(nameof(IApplication.CloseWindow), window);
		}

		public virtual void ActivateWindow(Window window)
		{
			Handler?.Invoke(nameof(IApplication.ActivateWindow), window);
		}

		void IApplication.ThemeChanged()
		{
			PlatformAppTheme = AppInfo.RequestedTheme;
		}

		protected virtual Window CreateWindow(IActivationState? activationState)
		{
			var windowCreator = activationState?.Context.Services.GetService<IWindowCreator>();
			var window = windowCreator?.CreateWindow(this, activationState);
			if (window is not null)
				return window;

			if (Windows.Count > 1)
#pragma warning disable CS0618 // Type or member is obsolete
				throw new NotImplementedException($"Either set {nameof(MainPage)} or override {nameof(Application.CreateWindow)}.");
#pragma warning restore CS0618 // Type or member is obsolete

			if (Windows.Count > 0)
				return Windows[0];

			if (_singleWindowMainPage is not null)
				return new Window(_singleWindowMainPage);

#pragma warning disable CS0618 // Type or member is obsolete
			throw new NotImplementedException($"Either set {nameof(MainPage)} or override {nameof(Application.CreateWindow)}.");
#pragma warning restore CS0618 // Type or member is obsolete
		}

		internal void AddWindow(Window window)
		{
			_windows.Add(window);

			if (window is Element windowElement)
			{
				AddLogicalChild(windowElement);
			}

			if (window is NavigableElement ne)
				ne.NavigationProxy.Inner = NavigationProxy;

			// Once the window has been attached to the application. 
			// The window will finish propagating events like `Appearing`.
			//
			// I could fire this from 'OnParentSet` inside Window but
			// I'd rather wait until Application is done wiring itself
			// up to the window before triggering any down stream life cycle
			// events.
			window.FinishedAddingWindowToApplication(this);

#if WINDOWS
			OnPlatformWindowAdded(window);
#endif
		}

#if WINDOWS
		// Windows-specific hook implemented in Application.Windows.cs
		partial void OnPlatformWindowAdded(Window window);
		partial void OnPlatformWindowRemoved(Window window);
#endif
	}
}
