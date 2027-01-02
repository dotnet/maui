#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A <see cref="VisualElement" /> that occupies the entire screen.
	/// </summary>
	/// <remarks><see cref = "Page" /> is primarily a base class for more useful derived types. Objects that are derived from the <see cref="Page"/> class are most prominently used as the top level UI element in .NET MAUI applications. In addition to their role as the main pages of applications, <see cref="Page"/> objects and their descendants can be used with navigation classes, such as <see cref="NavigationPage"/> or <see cref="FlyoutPage"/>, among others, to provide rich user experiences that conform to the expected behaviors on each platform.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	[ElementHandler<PageHandler>]
#if WINDOWS
	[WinRT.GeneratedBindableCustomProperty(["Title"], [])]
#endif
	public partial class Page : VisualElement, ILayout, IPageController, IElementConfiguration<Page>, IPaddingElement, ISafeAreaView2, IView, ITitledElement, IToolbarElement, ISafeAreaView, IConstrainedView
#if IOS
	,IiOSPageSpecifics
#endif
	{
		/// <summary>
		/// The identifier used by the internal messaging system to display an alert dialog.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		public const string AlertSignalName = "Microsoft.Maui.Controls.SendAlert";

		/// <summary>
		/// The identifier used by the internal messaging system to display a prompt dialog.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		public const string PromptSignalName = "Microsoft.Maui.Controls.SendPrompt";

		/// <summary>
		/// The identifier used by the internal messaging system to display an action sheet.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		public const string ActionSheetSignalName = "Microsoft.Maui.Controls.ShowActionSheet";

		[BindableProperty<bool>]
		internal static readonly BindableProperty IgnoresContainerAreaProperty = BindableProperty<bool>.CreateCompatible(nameof(IgnoresContainerArea), typeof(Page), false);

		/// <summary>Bindable property for <see cref="BackgroundImageSource"/>.</summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty BackgroundImageSourceProperty = BindableProperty<ImageSource>.CreateCompatible(nameof(BackgroundImageSource), typeof(Page), default(ImageSource));

		/// <summary>Bindable property for <see cref="Padding"/>.</summary>
		[BindableProperty<Thickness>]
		public static readonly BindableProperty PaddingProperty = PaddingElement.PaddingProperty;

		/// <summary>Bindable property for <see cref="Title"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TitleProperty = BindableProperty<string>.CreateCompatible(nameof(Title), typeof(Page), null);

		/// <summary>Bindable property for <see cref="IconImageSource"/>.</summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty IconImageSourceProperty = BindableProperty<ImageSource>.CreateCompatible(nameof(IconImageSource), typeof(Page), default(ImageSource), propertyChanged: OnImageSourceChanged);

		PlatformConfigurationRegistry<Page> _platformConfigurationRegistry;

		bool _hasAppeared;
		private protected bool HasAppeared => _hasAppeared;

		internal View TitleView;

		readonly List<Action> _pendingActions = new List<Action>();
		EventHandler _rootPageLoadedHandler;
		bool _hasLoadedAsRootPage;

		/// <summary>
		/// Initializes a new instance of the <see cref="Page"/> class.
		/// </summary>
		public Page()
		{
			var toolbarItems = new ObservableCollection<ToolbarItem>();
			toolbarItems.CollectionChanged += OnToolbarItemsCollectionChanged;
			ToolbarItems = toolbarItems;

			var menuBarItems = new ObservableCollection<MenuBarItem>();
			var owner = new WeakReference<Page>(this);
			menuBarItems.CollectionChanged += (sender, args) =>
			{
				if (owner.TryGetTarget(out var page))
					page.OnToolbarItemsCollectionChanged(sender, args);
			};
			MenuBarItems = menuBarItems;

			//if things were added in base ctor (through implicit styles), the items added aren't properly parented
			if (InternalChildren.Count > 0)
				InternalChildrenOnCollectionChanged(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, InternalChildren));

			InternalChildren.CollectionChanged += InternalChildrenOnCollectionChanged;
			this.NavigatedTo += FlushPendingActions;
		}

		/// <summary>
		/// Gets or sets the <see cref="ImageSource"/> that will be used as the background for this page. This is a bindable property.
		/// </summary>
		public ImageSource BackgroundImageSource
		{
			get { return GetValue((BindableProperty<ImageSource>)BackgroundImageSourceProperty); }
			set { SetValue((BindableProperty<ImageSource>)BackgroundImageSourceProperty, value); }
		}

		/// <summary>
		/// Gets or sets the <see cref="ImageSource"/> to be used for the icon associated to this page. This is a bindable property.
		/// </summary>
		/// <remarks>For example, this icon might be shown in the flyout menu or a tab bar together with <see cref="Title"/>.</remarks>
		public ImageSource IconImageSource
		{
			get { return GetValue((BindableProperty<ImageSource>)IconImageSourceProperty); }
			set { SetValue((BindableProperty<ImageSource>)IconImageSourceProperty, value); }
		}

		/// <summary>
		/// Gets or sets the space between the content of the page and its border. This is a bindable property.
		/// </summary>
		public Thickness Padding
		{
			get { return GetValue((BindableProperty<Thickness>)PaddingElement.PaddingProperty); }
			set { SetValue((BindableProperty<Thickness>)PaddingElement.PaddingProperty, value); }
		}


		Thickness IPaddingElement.PaddingDefaultValueCreator()
		{
			return default(Thickness);
		}

		void IPaddingElement.OnPaddingPropertyChanged(Thickness oldValue, Thickness newValue)
		{
			(this as IView).InvalidateMeasure();
		}



		/// <summary>
		/// Gets or sets the page's title.
		/// </summary>
		/// <remarks>For example, this title might be shown in the flyout menu or a tab bar together with <see cref="IconImageSource"/>.</remarks>
		public string Title
		{
			get { return GetValue((BindableProperty<string>)TitleProperty); }
			set { SetValue((BindableProperty<string>)TitleProperty, value); }
		}

		/// <summary>
		/// Gets the <see cref="ToolbarItem"/> objects for this page, implemented in a platform-specific manner.
		/// </summary>
		public IList<ToolbarItem> ToolbarItems { get; internal set; }

		/// <summary>
		/// Gets the <see cref="MenuBarItem"/> objects for this page, implemented in a platform-specific manner.
		/// </summary>
		public IList<MenuBarItem> MenuBarItems { get; internal set; }

		/// <summary>
		/// Gets or sets the area this page is contained in.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]

		[Obsolete("This property is obsolete and will be removed in a future version. Use Bounds instead.")]
		public Rect ContainerArea
		{
			get { return Bounds; }
			set
			{
			}
		}

		/// <summary>
		/// Gets or sets a value that determines whether to ignore the <see cref="ContainerArea"/>. This is a bindable property.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public bool IgnoresContainerArea
		{
			get { return GetValue((BindableProperty<bool>)IgnoresContainerAreaProperty); }
			set { SetValue((BindableProperty<bool>)IgnoresContainerAreaProperty, value); }
		}

		/// <summary>
		/// Gets the internal collection of child elements contained in this page.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		// TODO: Mark this obsolete and fix everywhere that references this property to use the more correct add/remove logical children
		public ObservableCollection<Element> InternalChildren { get; } = new ObservableCollection<Element>();

#if IOS || MACCATALYST
		/// <inheritdoc/>
#pragma warning disable CS0618 // Type or member is obsolete
		bool ISafeAreaView.IgnoreSafeArea => !On<PlatformConfiguration.iOS>().UsingSafeArea();
#pragma warning restore CS0618 // Type or member is obsolete
#else
		// Installed only when an app uses the iOS platform-specific API.
		internal static Func<Page, bool> UsingSafeArea { get; set; }

		/// <inheritdoc/>
		bool ISafeAreaView.IgnoreSafeArea => !(UsingSafeArea?.Invoke(this) ?? false);
#endif

		bool IConstrainedView.HasFixedConstraints => true;

#if IOS
		/// <inheritdoc/>
		bool IiOSPageSpecifics.IsHomeIndicatorAutoHidden
		{
			get
			{
				if (Parent is Page page && page.IsSet(PlatformConfiguration.iOSSpecific.Page.PrefersHomeIndicatorAutoHiddenProperty))
					return page.On<PlatformConfiguration.iOS>().PrefersHomeIndicatorAutoHidden();

				return On<PlatformConfiguration.iOS>().PrefersHomeIndicatorAutoHidden();
			}
		}

		/// <inheritdoc/>
		int IiOSPageSpecifics.PrefersStatusBarHiddenMode
		{
			get
			{
				if (Parent is Page page && page.IsSet(PlatformConfiguration.iOSSpecific.Page.PrefersHomeIndicatorAutoHiddenProperty))
					return (int)page.On<PlatformConfiguration.iOS>().PrefersStatusBarHidden();

				return (int)On<PlatformConfiguration.iOS>().PrefersStatusBarHidden();
			}
		}

		/// <inheritdoc/>
		int IiOSPageSpecifics.PreferredStatusBarUpdateAnimationMode
		{
			get
			{
				if (Parent is Page page && page.IsSet(PlatformConfiguration.iOSSpecific.Page.PrefersHomeIndicatorAutoHiddenProperty))
					return (int)page.On<PlatformConfiguration.iOS>().PreferredStatusBarUpdateAnimation();

				return (int)On<PlatformConfiguration.iOS>().PreferredStatusBarUpdateAnimation();
			}
		}
#endif

		/// <inheritdoc/>
		Thickness ISafeAreaView2.SafeAreaInsets
		{
			set
			{
				On<PlatformConfiguration.iOS>().SetSafeAreaInsets(value);
			}
		}

		/// <inheritdoc cref="ISafeAreaView2.GetSafeAreaRegionsForEdge"/>
		SafeAreaRegions ISafeAreaView2.GetSafeAreaRegionsForEdge(int edge)
		{
			var ignoreSafeArea = ((ISafeAreaView)this).IgnoreSafeArea;
			if (ignoreSafeArea)
			{
				return SafeAreaRegions.None; // If legacy says "ignore", return None (edge-to-edge)
			}
			else
			{
				return SafeAreaRegions.Container; // If legacy says "don't ignore", return Container
			}
		}

		/// <inheritdoc cref="ISafeAreaView2.HasExplicitSafeAreaEdges"/>
		// Base Page uses legacy IgnoreSafeArea behavior, not the SafeAreaEdges property.
		bool ISafeAreaView2.HasExplicitSafeAreaEdges => false;

		/// <summary>
		/// Raised when the children of this page, and thus potentially the layout, have changed.
		/// </summary>
		[Obsolete("Use SizeChanged.")]
#pragma warning disable CS0067 // Type or member is obsolete
		public event EventHandler LayoutChanged;
#pragma warning disable CS0067 // Type or member is obsolete

		/// <summary>
		/// Raised when this page is visually appearing on screen.
		/// </summary>
		public event EventHandler Appearing;

		/// <summary>
		/// Raised when this page is visually disappearing from the screen.
		/// </summary>
		public event EventHandler Disappearing;

		/// <inheritdoc cref="DisplayActionSheetAsync(string, string, string, FlowDirection, string[])"/>
		[Obsolete("Use DisplayActionSheetAsync instead")]
		public Task<string> DisplayActionSheet(string title, string cancel, string destruction, params string[] buttons)
			=> DisplayActionSheetAsync(title, cancel, destruction, FlowDirection.MatchParent, buttons);

		/// <inheritdoc cref="DisplayActionSheetAsync(string, string, string, FlowDirection, string[])"/>
		[Obsolete("Use DisplayActionSheetAsync instead")]
		public Task<string> DisplayActionSheet(string title, string cancel, string destruction, FlowDirection flowDirection, params string[] buttons)
			=> DisplayActionSheetAsync(title, cancel, destruction, flowDirection, buttons);

		/// <inheritdoc cref="DisplayActionSheetAsync(string, string, string, FlowDirection, string[])"/>
		public Task<string> DisplayActionSheetAsync(string title, string cancel, string destruction, params string[] buttons)
			=> DisplayActionSheetAsync(title, cancel, destruction, FlowDirection.MatchParent, buttons);

		/// <summary>
		/// Displays a platform action sheet, allowing the application user to choose from several buttons.
		/// </summary>
		/// <param name="title">Title of the displayed action sheet. Can be <see langword="null"/> to hide the title.</param>
		/// <param name="cancel">Text to be displayed in the 'Cancel' button. Can be null to hide the cancel action.</param>
		/// <param name="destruction">Text to be displayed in the 'Destruct' button. Can be <see langword="null"/> to hide the destructive option.</param>
		/// <param name="flowDirection">The flow direction to be used by the action sheet.</param>
		/// <param name="buttons">Text labels for additional buttons.</param>
		/// <returns>A <see cref="Task"/> that displays an action sheet and returns the string caption of the button pressed by the user.</returns>
		/// <remarks>Developers should be aware that Windows line endings, CR-LF, only work on Windows systems, and are incompatible with iOS and Android. A particular consequence of this is that characters that appear after a CR-LF, (For example, in the title) may not be displayed on non-Windows platforms. Developers must use the correct line endings for each of the targeted systems.</remarks>
		public Task<string> DisplayActionSheetAsync(string title, string cancel, string destruction, FlowDirection flowDirection, params string[] buttons)
		{
			var args = new ActionSheetArguments(title, cancel, destruction, buttons);

			args.FlowDirection = flowDirection;

			var window = Window;
			if (IsPlatformEnabled && !IsWaitingForRootPageLoad)
			{
				if (window is null)
				{
					Trace.WriteLine("DisplayActionSheetAsync: Window is null, action sheet will not be shown. This can happen if the page is not attached to a window.");
					args.SetResult(cancel);
					return args.Result.Task;
				}
				window.AlertManager.RequestActionSheet(this, args);
			}
			else
			{
				QueuePendingDialog(() =>
				{
					var w = Window;
					if (w is not null)
						w.AlertManager.RequestActionSheet(this, args);
					else
					{
						Trace.WriteLine("DisplayActionSheetAsync: Window is null, action sheet will not be shown. This can happen if the page is not attached to a window.");
						args.SetResult(cancel);
					}
				});
			}

			return args.Result.Task;
		}

		/// <inheritdoc cref="DisplayAlertAsync(string, string, string, string, FlowDirection)"/>
		[Obsolete("Use DisplayAlertAsync instead")]
		public Task DisplayAlert(string title, string message, string cancel)

			=> DisplayAlertAsync(title, message, null, cancel, FlowDirection.MatchParent);

		/// <inheritdoc cref="DisplayAlertAsync(string, string, string, string, FlowDirection)"/>
		[Obsolete("Use DisplayAlertAsync instead")]
		public Task<bool> DisplayAlert(string title, string message, string accept, string cancel)
			=> DisplayAlertAsync(title, message, accept, cancel, FlowDirection.MatchParent);

		/// <inheritdoc cref="DisplayAlertAsync(string, string, string, string, FlowDirection)"/>
		[Obsolete("Use DisplayAlertAsync instead")]
		public Task DisplayAlert(string title, string message, string cancel, FlowDirection flowDirection)
			=> DisplayAlertAsync(title, message, null, cancel, flowDirection);

		/// <inheritdoc cref="DisplayAlertAsync(string, string, string, string, FlowDirection)"/>
		[Obsolete("Use DisplayAlertAsync instead")]
		public Task<bool> DisplayAlert(string title, string message, string accept, string cancel, FlowDirection flowDirection)
			=> DisplayAlertAsync(title, message, accept, cancel, flowDirection);

		/// <inheritdoc cref="DisplayAlertAsync(string, string, string, string, FlowDirection)"/>
		public Task DisplayAlertAsync(string title, string message, string cancel)
			=> DisplayAlertAsync(title, message, null, cancel, FlowDirection.MatchParent);

		/// <inheritdoc cref="DisplayAlertAsync(string, string, string, string, FlowDirection)"/>
		public Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel)
			=> DisplayAlertAsync(title, message, accept, cancel, FlowDirection.MatchParent);

		/// <inheritdoc cref="DisplayAlertAsync(string, string, string, string, FlowDirection)"/>
		public Task DisplayAlertAsync(string title, string message, string cancel, FlowDirection flowDirection)
			=> DisplayAlertAsync(title, message, null, cancel, flowDirection);

		/// <summary>
		/// Displays an alert dialog to the application user with a single cancel button.
		/// </summary>
		/// <param name="title">The title of the alert dialog. Can be <see langword="null"/> to hide the title.</param>
		/// <param name="message">The body text of the alert dialog.</param>
		/// <param name="accept">Text to be displayed on the 'Accept' button. Can be <see langword="null"/> to hide this button.</param>
		/// <param name="cancel">Text to be displayed on the 'Cancel' button.</param>
		/// <param name="flowDirection">The flow direction to be used by the alert.</param>
		/// <returns>A <see cref="Task"/> that contains the user's choice as a <see cref="bool"/> value. <see langword="true"/> indicates that the user accepted the alert. <see langword="false"/> indicates that the user cancelled the alert.</returns>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="cancel"/> is <see langword="null"/> or empty.</exception>
		/// <remarks>An alert requested during startup of a window's root page is deferred until the page is loaded.</remarks>
		public Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel, FlowDirection flowDirection)
		{
			if (string.IsNullOrEmpty(cancel))
			{
				throw new ArgumentNullException(nameof(cancel));
			}

			var args = new AlertArguments(title, message, accept, cancel);
			args.FlowDirection = flowDirection;

			var window = Window;
			if (IsPlatformEnabled && !IsWaitingForRootPageLoad)
			{
				if (window is null)
				{
					Trace.WriteLine("DisplayAlertAsync: Window is null, alert will not be shown. This can happen if the page is not attached to a window.");
					args.SetResult(false);
					return args.Result.Task;
				}
				window.AlertManager.RequestAlert(this, args);
			}
			else
			{
				QueuePendingDialog(() =>
				{
					var w = Window;
					if (w is not null)
						w.AlertManager.RequestAlert(this, args);
					else
					{
						Trace.WriteLine("DisplayAlertAsync: Window is null, alert will not be shown. This can happen if the page is not attached to a window.");
						args.SetResult(false);
					}
				});
			}

			return args.Result.Task;
		}

		/// <summary>
		/// Displays a prompt dialog to the application user with the intent to capture a single string value.
		/// </summary>
		/// <param name="title">The title of the prompt dialog.</param>
		/// <param name="message">The body text of the prompt dialog.</param>
		/// <param name="accept">Text to be displayed on the 'Accept' button.</param>
		/// <param name="cancel">Text to be displayed on the 'Cancel' button.</param>
		/// <param name="placeholder">The placeholder text to display in the prompt. Can be <see langword="null"/> when no placeholder is desired.</param>
		/// <param name="maxLength">The maximum length of the user response.</param>
		/// <param name="keyboard">The keyboard type to use for the user response.</param>
		/// <param name="initialValue">A pre-defined response that will be displayed, and which can be edited by the user.</param>
		/// <returns>A <see cref="Task"/> that displays a prompt display and returns the string value as entered by the user.</returns>
		public Task<string> DisplayPromptAsync(string title, string message, string accept = "OK", string cancel = "Cancel", string placeholder = null, int maxLength = -1, Keyboard keyboard = default(Keyboard), string initialValue = "")
			=> DisplayPromptAsync(title, message, accept, cancel, placeholder, maxLength, keyboard, initialValue, initialSelection: null);

		/// <summary>
		/// Displays a prompt dialog to the application user with the intent to capture a single string value.
		/// </summary>
		/// <param name="title">The title of the prompt dialog.</param>
		/// <param name="message">The body text of the prompt dialog.</param>
		/// <param name="accept">Text to be displayed on the 'Accept' button.</param>
		/// <param name="cancel">Text to be displayed on the 'Cancel' button.</param>
		/// <param name="placeholder">The placeholder text to display in the prompt. Can be <see langword="null"/> when no placeholder is desired.</param>
		/// <param name="maxLength">The maximum length of the user response.</param>
		/// <param name="keyboard">The keyboard type to use for the user response.</param>
		/// <param name="initialValue">A pre-defined response that will be displayed, and which can be edited by the user.</param>
		/// <param name="initialSelection">The selection preset to apply once when the prompt is initially presented. <see cref="PromptTextSelection.None"/> places the caret at the end without selecting text.</param>
		/// <returns>A <see cref="Task"/> that displays a prompt display and returns the string value as entered by the user.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="initialSelection"/> is not a defined preset.</exception>
		/// <remarks>All arguments are required to preserve overload resolution for existing calls with null or default arguments.</remarks>
		/// <example>
		/// <code>
		/// await DisplayPromptAsync("Rename", "File name:", "OK", "Cancel", null, -1, null,
		///     "Report.pdf", initialSelection: PromptTextSelection.All);
		/// </code>
		/// </example>
		public Task<string> DisplayPromptAsync(string title, string message, string accept, string cancel, string placeholder, int maxLength, Keyboard keyboard, string initialValue, PromptTextSelectionPreset initialSelection)
			=> DisplayPromptAsync(title, message, accept, cancel, placeholder, maxLength, keyboard, initialValue, PromptTextSelection.FromPreset(initialSelection));

		/// <summary>Displays a prompt dialog with an optional one-time initial text selection.</summary>
		/// <param name="title">The title of the prompt dialog.</param>
		/// <param name="message">The body text of the prompt dialog.</param>
		/// <param name="accept">Text to be displayed on the 'Accept' button.</param>
		/// <param name="cancel">Text to be displayed on the 'Cancel' button.</param>
		/// <param name="placeholder">The placeholder text, or null when no placeholder is desired.</param>
		/// <param name="maxLength">The maximum length of the user response.</param>
		/// <param name="keyboard">The keyboard type to use for the user response.</param>
		/// <param name="initialValue">A pre-defined response that can be edited by the user.</param>
		/// <param name="initialSelection">The initial range or caret position, or null to keep native selection behavior.</param>
		/// <returns>A task returning the entered text, or null if the prompt is canceled.</returns>
		/// <remarks>
		/// Selection uses UTF-16 offsets clamped to the displayed text and is not reapplied on refocus.
		/// All arguments are required to preserve overload resolution for existing calls with null or default arguments.
		/// </remarks>
		/// <example>
		/// <code>
		/// await DisplayPromptAsync("Rename", "File name:", "OK", "Cancel", null, -1, null,
		///     "Report.pdf", initialSelection: new PromptTextSelection(0, 6));
		/// await DisplayPromptAsync("Rename", "File name:", "OK", "Cancel", null, -1, null,
		///     "Report.pdf", initialSelection: new PromptTextSelection(6, 0));
		/// </code>
		/// </example>
		public Task<string> DisplayPromptAsync(string title, string message, string accept, string cancel, string placeholder, int maxLength, Keyboard keyboard, string initialValue, PromptTextSelection initialSelection)
		{
			var args = new PromptArguments(title, message, accept, cancel, placeholder, maxLength, keyboard, initialValue, initialSelection);

			var window = Window;
			if (IsPlatformEnabled && !IsWaitingForRootPageLoad)
			{
				if (window is null)
				{
					Trace.WriteLine("DisplayPromptAsync: Window is null, prompt will not be shown. This can happen if the page is not attached to a window.");
					args.SetResult(null);
					return args.Result.Task;
				}
				window.AlertManager.RequestPrompt(this, args);
			}
			else
			{
				QueuePendingDialog(() =>
				{
					var w = Window;
					if (w is not null)
						w.AlertManager.RequestPrompt(this, args);
					else
					{
						Trace.WriteLine("DisplayPromptAsync: Window is null, prompt will not be shown. This can happen if the page is not attached to a window.");
						args.SetResult(null);
					}
				});
			}

			return args.Result.Task;
		}

		bool IsWaitingForRootPageLoad => !_hasLoadedAsRootPage && Window?.Page == this && !IsLoaded;

		void QueuePendingDialog(Action action)
		{
			_pendingActions.Add(action);
			if (IsPlatformEnabled && IsWaitingForRootPageLoad)
			{
				WatchForRootPageLoad();
			}
		}

		internal void WatchForRootPageLoad()
		{
			if (_rootPageLoadedHandler is not null || (_hasLoadedAsRootPage && _pendingActions.Count == 0))
			{
				return;
			}

			_rootPageLoadedHandler = OnRootPageLoaded;
			Loaded += _rootPageLoadedHandler;
		}

		internal void ResetRootPageLoad()
		{
			_hasLoadedAsRootPage = false;
			StopWatchingRootPageLoad();
		}

		void OnRootPageLoaded(object sender, EventArgs e)
		{
			if (_rootPageLoadedHandler is null || Window?.Page != this)
			{
				return;
			}

			_hasLoadedAsRootPage = true;
			StopWatchingRootPageLoad();

			if (_pendingActions.Count != 0)
			{
				FlushPendingActions(sender, e);
			}
		}

		void StopWatchingRootPageLoad()
		{
			if (_rootPageLoadedHandler is { } handler)
			{
				_rootPageLoadedHandler = null;
				Loaded -= handler;
			}
		}

		void FlushPendingActions(object sender, EventArgs e)
		{
			if (IsWaitingForRootPageLoad)
			{
				return;
			}

			NavigatedTo -= FlushPendingActions;
			if (_pendingActions.Count == 0)
			{
				return;
			}

			var actionsToProcess = _pendingActions.ToList();
			_pendingActions.Clear();
			foreach (var pendingAction in actionsToProcess)
			{
				pendingAction();
			}
		}

		/// <summary>
		/// Forces the page to perform a layout pass.
		/// </summary>
		public void ForceLayout()
		{
			SizeAllocated(Width, Height);
		}

		/// <summary>
		/// Calls <see cref="OnBackButtonPressed"/>.
		/// </summary>
		/// <returns><see langword="true"/> when the back navigation was handled by the <see cref="OnBackButtonPressed"/> override, otherwise <see langword="false"/>.</returns>
		public bool SendBackButtonPressed()
		{
#if WINDOWS
			if (this is Shell shell)
				return shell.SendBackButtonPressedWithOrigin(null);
#endif
			return OnBackButtonPressed();
		}

		bool? _hasBackButtonPressedOverride;

		/// <summary>
		/// Whether an app or third-party type overrides <see cref="OnBackButtonPressed"/>. Types in this assembly don't
		/// override it (their behavior lives in <see cref="OnFrameworkBackButtonPressed"/>), so any override is external.
		/// </summary>
		/// <remarks>
		/// Delegates bound to the same page are equal exactly when the virtual call resolves to <see cref="Page"/>'s own
		/// implementation. This avoids <c>Delegate.Method</c>, whose first call on Native AOT builds a reverse lookup of
		/// every method entry point in the app (about 1.4 MB).
		/// </remarks>
		internal bool HasBackButtonPressedOverride =>
			_hasBackButtonPressedOverride ??= ComputeHasBackButtonPressedOverride();

		bool ComputeHasBackButtonPressedOverride()
		{
			if (GetType() == typeof(Page))
				return false;

			if (CreatePageOnBackButtonPressed() is Func<bool> pageImplementation)
				return !new Func<bool>(OnBackButtonPressed).Equals(pageImplementation);

			// Only types outside this assembly that derive from Page directly get here; none can supply a
			// non-virtual delegate to Page's implementation, so fall back to reflection.
			return new Func<bool>(OnBackButtonPressed).Method.DeclaringType != typeof(Page);
		}

		/// <summary>
		/// Returns a non-virtual delegate to <see cref="Page.OnBackButtonPressed"/> bound to this page, or <see langword="null"/>
		/// when it can't be created. Every type in this assembly that derives from <see cref="Page"/> directly overrides it with
		/// <c>base.OnBackButtonPressed</c>.
		/// </summary>
		private protected virtual Func<bool> CreatePageOnBackButtonPressed() => null;

		/// <summary>
		/// Lays out the child elements when the layout is invalidated.
		/// </summary>
		/// <param name="x">X-coordinate of the top left corner of the bounding rectangle.</param>
		/// <param name="y">Y-coordinate of the top left corner of the bounding rectangle.</param>
		/// <param name="width">Width of the bounding rectangle.</param>
		/// <param name="height">Height of the bounding rectangle.</param>
		[Obsolete("Use ArrangeOverride instead")]
		protected virtual void LayoutChildren(double x, double y, double width, double height)
		{
		}

		/// <summary>
		/// When overridden in a derived class, allows application developers to customize behavior immediately prior to the page becoming visible.
		/// </summary>
		protected virtual void OnAppearing()
		{
		}

		/// <summary>
		/// Determines the behavior when the back button of the page is pressed.
		/// </summary>
		/// <returns><see langword="true"/> when the back navigation was handled by the override, otherwise <see langword="false"/>.</returns>
		/// <remarks>
		/// <para>Application developers can override this method to provide behavior when the back button is pressed. 
		/// When overridden to handle or cancel the navigation yourself, this method should return <see langword="true"/>.</para>
		/// </remarks>
		protected virtual bool OnBackButtonPressed() => OnFrameworkBackButtonPressed();

		/// <summary>
		/// The framework's back button behavior for this page type. Types in this assembly override this instead of
		/// <see cref="OnBackButtonPressed"/>, so that <see cref="HasBackButtonPressedOverride"/> can tell app overrides apart
		/// without reflection.
		/// </summary>
		private protected virtual bool OnFrameworkBackButtonPressed()
		{
			if (RealParent is BaseShellItem || RealParent is Shell)
				return false;

			var window = RealParent as Window;
			if (window == null || this == window.Page)
				return false;

			// A sheet the user may not dismiss consumes the back button, as it does the dismissal gestures.
			if (BottomSheet.IsPresentedAsBottomSheet(this) && !BottomSheet.GetIsDismissible(this))
				return true;

			var canceled = false;
			EventHandler handler = (sender, args) => { canceled = true; };
			window.PopCanceled += handler;
			Navigation
				.PopModalAsync()
				.FireAndForget(Handler);

			window.PopCanceled -= handler;
			return !canceled;
		}

		/// <summary>
		/// Invoked whenever the binding context of the page changes. Override this method to add class handling for this event.
		/// </summary>
		protected override void OnBindingContextChanged()
		{
			base.OnBindingContextChanged();
			foreach (ToolbarItem toolbarItem in ToolbarItems)
			{
				SetInheritedBindingContext(toolbarItem, BindingContext);
			}

			foreach (MenuBarItem menubarItem in MenuBarItems)
			{
				SetInheritedBindingContext(menubarItem, BindingContext);
			}

			if (TitleView != null)
				SetInheritedBindingContext(TitleView, BindingContext);

			if (Shell.GetBackButtonBehavior(this) is { } buttonBehavior)
				SetInheritedBindingContext(buttonBehavior, BindingContext);

			if (Shell.GetSearchHandler(this) is { } searchHandler)
				SetInheritedBindingContext(searchHandler, BindingContext);
		}


		internal override void OnChildMeasureInvalidated(VisualElement child, InvalidationTrigger trigger)
		{
			OnChildMeasureInvalidated(child, InvalidationEventArgs.GetCached(trigger));
			var propagatedTrigger = GetPropagatedTrigger(trigger);
			InvokeMeasureInvalidated(propagatedTrigger);
		}

		/// <summary>
		/// Indicates that the preferred size of a child <see cref="Element"/> has changed.
		/// </summary>
		/// <param name="sender">The object that raised the event.</param>
		/// <param name="e">The event arguments.</param>
		protected virtual void OnChildMeasureInvalidated(object sender, EventArgs e)
		{
		}

		/// <summary>
		/// When overridden in a derived class, allows the application developer to customize behavior as the page disappears.
		/// </summary>
		/// <remarks>
		/// This method is called when the page disappears due to navigating away from the page within the app. It is <b>not</b> called when the app disappears due to an event external to the app (e.g. user navigates to the home screen or another app, a phone call is received, the device is locked, the device is turned off).
		/// </remarks>
		protected virtual void OnDisappearing()
		{
		}

		/// <summary>
		/// Called when the page's <see cref="Element.Parent"/> property has changed.
		/// </summary>
		/// <exception cref="InvalidOperationException">Thrown when the page's <see cref="Element.RealParent"/> can't be casted to <see cref="Page"/> or <see cref="BaseShellItem"/>.</exception>
		protected override void OnParentSet()
		{
			if (!Application.IsApplicationOrWindowOrNull(RealParent) && !(RealParent is Page) && !(RealParent is BaseShellItem))
				throw new InvalidOperationException("Parent of a Page must also be a Page");
			base.OnParentSet();
		}

		/// <summary>
		/// Indicates that the page has been assigned a size.
		/// </summary>
		/// <param name="width">The width allocated to the page.</param>
		/// <param name="height">The height allocated to the page.</param>
		protected override void OnSizeAllocated(double width, double height)
		{
			base.OnSizeAllocated(width, height);

			if (Handler is null)
			{
#pragma warning disable CS0618 // Type or member is obsolete
				UpdateChildrenLayout();
#pragma warning restore CS0618 // Type or member is obsolete
			}
		}

		/// <summary>
		/// Requests that the child <see cref="Element"/>s of the page update their layouts.
		/// </summary>
		[Obsolete("Use ArrangeOverride instead")]
		protected void UpdateChildrenLayout()
		{

		}

		internal void OnAppearing(Action action)
		{
			if (_hasAppeared)
				action();
			else
			{
				EventHandler eventHandler = null;
				eventHandler = (_, __) =>
				{
					this.Appearing -= eventHandler;
					action();
				};

				this.Appearing += eventHandler;
			}
		}

		/// <summary>
		/// Sends the signal to the page that it is about to visually appear on screen.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendAppearing()
		{
			// Only fire appearing if the page has been added to the windows
			// Visual Hierarchy
			// The window/application will take care of re-firing this appearing 
			// if it needs to
			var window = this.FindParentOfType<IWindow>();
			if (window?.Parent == null)
			{
				return;
			}

			if (_hasAppeared)
				return;

			_hasAppeared = true;

			OnAppearing();
			Appearing?.Invoke(this, EventArgs.Empty);

			// Refresh Enabled on the predictive back callback so the animation preview reflects the new state.
			// Guard with Window.Page check so only the outermost SendAppearing in a recursive chain fires
			// once, avoiding redundant re-walks in deep hierarchies (e.g. Window → Shell → NavigationPage → ContentPage).
			var mauiWindow = this.Window as Window;
			if (mauiWindow?.Page == this)
			{
				mauiWindow.NotifyNavigationStateChanged();
			}

			var pageContainer = this as IPageContainer<Page>;
			pageContainer?.CurrentPage?.SendAppearing();

			FindApplication(this)?.OnPageAppearing(this);
		}

		/// <summary>
		/// Sends the signal to the page that it is about to be visually hidden from the screen.
		/// </summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void SendDisappearing()
		{
			if (!_hasAppeared)
				return;

			_hasAppeared = false;
			// Disappearing callbacks can detach the page before the application is notified.
			var application = FindApplication(this);

			var pageContainer = this as IPageContainer<Page>;
			pageContainer?.CurrentPage?.SendDisappearing();

			OnDisappearing();
			Disappearing?.Invoke(this, EventArgs.Empty);

			application?.OnPageDisappearing(this);
		}

		Application FindApplication(Element element)
		{
			if (element == null)
				return null;

			return (element.Parent is Application app) ? app : FindApplication(element.Parent);
		}

		void InternalChildrenOnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			if (e.OldItems != null)
			{
				for (var i = 0; i < e.OldItems.Count; i++)
				{
					var item = (Element)e.OldItems[i];
					RemoveLogicalChild(item);
				}
			}

			if (e.NewItems != null)
			{
				int index = e.NewStartingIndex;

				foreach (Element item in e.NewItems)
				{
					int insertIndex = index;
					if (insertIndex < 0)
					{
						insertIndex = InternalChildren.IndexOf(item);
					}

					InsertLogicalChild(insertIndex, item);

					if (index >= 0)
					{
						index++;
					}
				}
			}
		}

		void OnToolbarItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (args.NewItems != null)
			{
				foreach (IElementDefinition item in args.NewItems)
					item.Parent = this;
			}

			if (args.OldItems != null)
			{
				foreach (IElementDefinition item in args.OldItems)
					item.Parent = null;
			}
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Page> On<T>() where T : IConfigPlatform
		{
			return (_platformConfigurationRegistry ??= new PlatformConfigurationRegistry<Page>(this)).On<T>();
		}

		internal void SetTitleView(View oldTitleView, View newTitleView)
		{
			TitleView = newTitleView;
		}

		internal bool HasNavigatedTo { get; private set; }

		/// <inheritdoc/>
		Paint IView.Background
		{
			get
			{
				var background = Background;
				if (background is not null && !background.IsEmpty)
					return background.GetPaint();
				if (!ImageSource.IsNullOrEmpty(BackgroundImageSource))
					return new ImageSourcePaint(BackgroundImageSource);
				var backgroundColor = BackgroundColor;
				if (backgroundColor.IsNotDefault())
					return new SolidPaint(backgroundColor);

				return null;
			}
		}

		Toolbar _toolbar;

		IToolbar IToolbarElement.Toolbar
		{
			get => _toolbar;
		}

		internal Toolbar Toolbar
		{
			get => _toolbar;
			set => ToolbarElement.SetValue(ref _toolbar, value, Handler);
		}

		internal void SendNavigatedTo(NavigatedToEventArgs args, Func<bool, bool> shouldResetNavigationState = null)
		{
			// Prevent duplicate OnNavigatedTo during a single navigation burst (fixes #23902).
			if (HasNavigatedTo)
			{
				return;
			}

			HasNavigatedTo = true;
			try
			{
				NavigatedTo?.Invoke(this, args);
				OnNavigatedTo(args);

				if (shouldResetNavigationState?.Invoke(false) == true)
				{
					HasNavigatedTo = false;
					return;
				}

				// Cascade to child page (e.g. TabbedPage → CurrentPage).
				// On Pop, reset the child flag first — a prior tab change while a modal was open
				// can leave it true, which would incorrectly block the pop-return (fixes #35756).
				// PopToRoot is excluded: SendNavigatedFrom already resets all flags before PopToRoot cascades.
				var containerChild = (this as IPageContainer<Page>)?.CurrentPage;
				if (containerChild is not null)
				{
					if (args.NavigationType == NavigationType.Pop)
					{
						containerChild.HasNavigatedTo = false;
					}

					containerChild.SendNavigatedTo(args, shouldResetNavigationState);
				}

				if (shouldResetNavigationState?.Invoke(false) == true)
					HasNavigatedTo = false;
			}
			catch when (shouldResetNavigationState?.Invoke(true) == true)
			{
				HasNavigatedTo = false;
				throw;
			}
		}

		internal void SendNavigatingFrom(NavigatingFromEventArgs args)
		{
			NavigatingFrom?.Invoke(this, args);
			OnNavigatingFrom(args);
			(this as IPageContainer<Page>)?.CurrentPage?.SendNavigatingFrom(args);
		}

		internal void SendNavigatedFrom(NavigatedFromEventArgs args, bool disconnectHandlers = true)
		{
			HasNavigatedTo = false;
			NavigatedFrom?.Invoke(this, args);
			OnNavigatedFrom(args);
			(this as IPageContainer<Page>)?.CurrentPage?.SendNavigatedFrom(args, false);

			if (!disconnectHandlers)
			{
				return;
			}

			if (args.NavigationType == NavigationType.Pop ||
				args.NavigationType == NavigationType.PopToRoot)
			{
				// The root page of a ShellContent is never popped and isn't listed in ShellSection.Stack.
				// It gets here when a pop completes after another page was pushed on top of it.
				if (Parent is ShellContent)
				{
					return;
				}

#if IOS
				// Don't dispose Handlers too early on iOS!
				// iOS aggressively cleans up page Handlers during navigation, but if the page
				// is still in Shell's navigation stack, users can navigate back to it.
				// Disposing the Handler makes the page invisible.
				// So only dispose Handler if page not in current Shell stack
				if (Shell.Current != null)
				{
					// Check if this page is still referenced in Shell's navigation stack
					var currentStack = Shell.Current.CurrentItem?.CurrentItem?.Stack;
					if (currentStack?.Contains(this) == true)
					{
						// Page is still in navigation stack, don't dispose Handler
						return;
					}
				}
#endif

				if (!this.IsLoaded)
				{
					this.DisconnectHandlers();
				}
				else
				{
					this.OnUnloaded(() => this.DisconnectHandlers());
				}
			}
		}

		static void OnImageSourceChanged(BindableObject bindable, object oldvalue, object newValue)
		{
			if (oldvalue is ImageSource oldImageSource)
				oldImageSource.SourceChanged -= ((Page)bindable).OnImageSourceSourceChanged;

			if (newValue is ImageSource newImageSource)
				newImageSource.SourceChanged += ((Page)bindable).OnImageSourceSourceChanged;
		}

		void OnImageSourceSourceChanged(object sender, EventArgs e)
		{
			OnPropertyChanged(IconImageSourceProperty.PropertyName);
		}

		/// <summary>
		/// Raised after the page was navigated to.
		/// </summary>
		public event EventHandler<NavigatedToEventArgs> NavigatedTo;

		/// <summary>
		/// Raised before navigating away from the page.
		/// </summary>
		public event EventHandler<NavigatingFromEventArgs> NavigatingFrom;

		/// <summary>
		/// Raised after the page was navigated away from.
		/// </summary>
		public event EventHandler<NavigatedFromEventArgs> NavigatedFrom;

		/// <summary>
		/// When overridden in a derived class, allows application developers to customize behavior immediately after the page was navigated to.
		/// </summary>
		/// <param name="args">The event arguments.</param>
		protected virtual void OnNavigatedTo(NavigatedToEventArgs args) { }

		/// <summary>
		/// When overridden in a derived class, allows application developers to customize behavior immediately prior to the page being navigated away from.
		/// </summary>
		/// <param name="args">The event arguments.</param>
		protected virtual void OnNavigatingFrom(NavigatingFromEventArgs args) { }

		/// <summary>
		/// When overridden in a derived class, allows application developers to customize behavior immediately after the page was being navigated away from.
		/// </summary>
		/// <param name="args">The event arguments.</param>
		protected virtual void OnNavigatedFrom(NavigatedFromEventArgs args) { }

		/// <summary>
		/// Retrieves the parent window that contains the page.
		/// </summary>
		/// <returns>The <see cref="Window"/> instance that parents the page.</returns>
		public virtual Window GetParentWindow()
			=> this.FindParentOfType<Window>();

		private protected override string GetDebuggerDisplay()
		{
			var debugText = DebuggerDisplayHelpers.GetDebugText(nameof(BindingContext), BindingContext, nameof(Title), Title);
			return $"{this.GetType().FullName}: {debugText}";
		}
	}
}
