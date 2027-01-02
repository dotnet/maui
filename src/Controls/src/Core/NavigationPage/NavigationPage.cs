#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>A <see cref="Microsoft.Maui.Controls.Page"/> that manages the navigation and user-experience of a stack of other pages.</summary>
#if WINDOWS || ANDROID || IOS || MACCATALYST || TIZEN
	[ElementHandler<NavigationViewHandler>]
#endif
	public partial class NavigationPage : Page, IPageContainer<Page>, IBarElement, IElementConfiguration<NavigationPage>, IStackNavigationView, IToolbarElement
	{
		/// <summary>Bindable property for attached property <c>BackButtonTitle</c>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty BackButtonTitleProperty = BindableProperty<string>.CreateCompatible("BackButtonTitle", typeof(Page), null);

		/// <summary>Bindable property for attached property <c>BackButtonAccessibilityLabel</c>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty BackButtonAccessibilityLabelProperty = BindableProperty<string>.CreateCompatible("BackButtonAccessibilityLabel", typeof(Page), null);

		/// <summary>Bindable property for attached property <c>HasNavigationBar</c>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty HasNavigationBarProperty =
			BindableProperty<bool>.CreateCompatible("HasNavigationBar", typeof(Page), true);

		/// <summary>Bindable property for attached property <c>HasBackButton</c>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty HasBackButtonProperty = BindableProperty<bool>.CreateCompatible("HasBackButton", typeof(NavigationPage), true);

		/// <summary>Bindable property for <see cref="BarBackgroundColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BarBackgroundColorProperty = BarElement.BarBackgroundColorProperty;

		/// <summary>Bindable property for <see cref="BarBackground"/>.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty BarBackgroundProperty = BarElement.BarBackgroundProperty;

		/// <summary>Bindable property for <see cref="BarTextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BarTextColorProperty = BarElement.BarTextColorProperty;

		/// <summary>Bindable property for attached property <c>TitleIconImageSource</c>.</summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty TitleIconImageSourceProperty = BindableProperty<ImageSource>.CreateCompatible("TitleIconImageSource", typeof(NavigationPage), default(ImageSource));

		/// <summary>Bindable property for attached property <c>IconColor</c>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty IconColorProperty = BindableProperty<Color>.CreateCompatible("IconColor", typeof(NavigationPage), null);

		/// <summary>Bindable property for attached property <c>TitleView</c>.</summary>
		[BindableProperty<View>]
		public static readonly BindableProperty TitleViewProperty = BindableProperty<View>.CreateCompatible("TitleView", typeof(NavigationPage), null,
			propertyChanging: TitleViewPropertyChanging, propertyChanged: (bo, oldV, newV) => bo.AddRemoveLogicalChildren(oldV, newV));

		static readonly BindablePropertyKey CurrentPagePropertyKey = BindableProperty<Page>.CreateReadOnlyCompatible(nameof(CurrentPage), typeof(NavigationPage), null, propertyChanged: OnCurrentPageChanged);

		/// <summary>Bindable property for <see cref="CurrentPage"/>.</summary>
		[BindableProperty<Page>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty CurrentPageProperty = CurrentPagePropertyKey.BindableProperty;

		static readonly BindablePropertyKey RootPagePropertyKey = BindableProperty<Page>.CreateReadOnlyCompatible(nameof(RootPage), typeof(NavigationPage), null);
		/// <summary>Bindable property for <see cref="RootPage"/>.</summary>
		[BindableProperty<Page>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty RootPageProperty = RootPagePropertyKey.BindableProperty;

		INavigationPageController NavigationPageController => this;


		partial void Init();

		// Deferred NavigatedTo support (iOS/MacCatalyst only):
		// On iOS, the handler connects (OnHandlerChangedCore) before the Window parents
		// the page, so NavigationProxy.Inner is null at that point. If NavigatedTo fires
		// immediately, any PushModalAsync called from a NavigatedTo handler will silently
		// fail (NavigationProxy queues the request and returns Task.CompletedTask).
		// With the renderer, OnHandlerChangedCore was skipped (IsShimmed()=true) and
		// NavigatedTo fired later from the renderer's ViewDidAppear.
		// These partial methods let iOS defer SendNavigated to OnControllerAppeared
		// (ViewDidAppear), when Inner is wired. On Android/Windows these are no-ops
		// because Inner is already set before the handler connects.
		partial void ShouldDeferNavigatedTo(ref bool defer);
		partial void FireDeferredNavigatedTo();
		partial void OnHandlerDisconnected();

#if IOS || MACCATALYST
		// On iOS/MacCatalyst, default to legacy NavigationImpl (event-based).
		// UseHandlerNavigation() is called when NavigationViewHandler connects,
		// enabling MauiNavigationImpl (RequestNavigation-based).
		// This ensures the renderer fallback works without any special handling.
		const bool UseMauiHandler = false;
#else
		const bool UseMauiHandler = true;
#endif

		bool _setForMaui;

		/// <summary>Initializes a new instance of the <see cref="NavigationPage"/> class.</summary>
		public NavigationPage() : this(UseMauiHandler)
		{
		}

		/// <summary>Initializes a new instance of the <see cref="NavigationPage"/> class with the specified root page.</summary>
		/// <param name="root">The root page of the navigation stack.</param>
		public NavigationPage(Page root) : this(UseMauiHandler, root)
		{
		}

		internal NavigationPage(bool setforMaui, Page root = null)
		{
			_setForMaui = setforMaui;

			if (setforMaui)
				Navigation = new MauiNavigationImpl(this);
			else
				Navigation = new NavigationImpl(this);

			Init();

			if (root != null)
				PushPage(root);
		}

		/// <summary>
		/// Switches from legacy NavigationImpl to MauiNavigationImpl.
		/// Called when NavigationViewHandler connects on iOS/MacCatalyst.
		/// </summary>
		internal void UseHandlerNavigation()
		{
			if (!_setForMaui)
			{
				_setForMaui = true;

				var oldInner = NavigationProxy?.Inner;
				Navigation = new MauiNavigationImpl(this);
				if (oldInner is not null)
				{
					NavigationProxy.Inner = oldInner;
				}

				// Child pages' NavigationProxy.Inner still references the old proxy.
				// Re-wire them to the new one so PushModalAsync etc. route correctly.
				var newProxy = NavigationProxy;
				foreach (var child in InternalChildren)
				{
					if (child is NavigableElement nav)
					{
						nav.NavigationProxy.Inner = newProxy;
					}
				}
			}
		}

		/// <summary>Gets or sets the background color for the bar at the top of the NavigationPage. This is a bindable property.</summary>
		public Color BarBackgroundColor
		{
			get => GetValue((BindableProperty<Color>)BarElement.BarBackgroundColorProperty);
			set => SetValue((BindableProperty<Color>)BarElement.BarBackgroundColorProperty, value);
		}

		/// <summary>Gets or sets the brush used to paint the navigation bar background. This is a bindable property.</summary>
		public Brush BarBackground
		{
			get => GetValue((BindableProperty<Brush>)BarElement.BarBackgroundProperty);
			set => SetValue((BindableProperty<Brush>)BarElement.BarBackgroundProperty, value);
		}

		/// <summary>Gets or sets the text that appears on the bar at the top of the NavigationPage. This is a bindable property.</summary>
		public Color BarTextColor
		{
			get => GetValue((BindableProperty<Color>)BarElement.BarTextColorProperty);
			set => SetValue((BindableProperty<Color>)BarElement.BarTextColorProperty, value);
		}

		internal Task CurrentNavigationTask { get; set; }

		internal NavigationType NavigationType { get; set; }

		/// <summary>Internal API for Microsoft.Maui.Controls platform use.</summary>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		/// <param name="depth">The depth parameter.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public Page Peek(int depth)
		{
			if (depth < 0)
			{
				return null;
			}

			if (InternalChildren.Count <= depth)
			{
				return null;
			}

			return (Page)InternalChildren[InternalChildren.Count - depth - 1];
		}

		IEnumerable<Page> INavigationPageController.Pages => InternalChildren.Cast<Page>();

		int INavigationPageController.StackDepth
		{
			get { return InternalChildren.Count; }
		}

		/// <summary>The <see cref="Microsoft.Maui.Controls.Page"/> that is currently top-most on the navigation stack.</summary>
		public Page CurrentPage
		{
			get { return GetValue((BindableProperty<Page>)CurrentPageProperty); }
			private set { SetValueTyped<Page>(CurrentPagePropertyKey, value); }
		}

		/// <summary>The <see cref="Microsoft.Maui.Controls.Page"/> that is the root of the navigation stack.</summary>
		public Page RootPage
		{
			get { return GetValue((BindableProperty<Page>)RootPageProperty); }
			private set { SetValueTyped<Page>(RootPagePropertyKey, value); }
		}

		static void TitleViewPropertyChanging(BindableObject bindable, object oldValue, object newValue)
		{
			if (oldValue == newValue)
				return;

			if (bindable is Page page)
			{
				page.SetTitleView((View)oldValue, (View)newValue);
			}
		}

		/// <summary>The title of the back button for the specified <paramref name="page"/>.</summary>
		/// <param name="page">The <see cref="Microsoft.Maui.Controls.Page"/> whose back-button's title is being requested.</param>
		/// <returns>The title of the back button that would be shown if the specified <paramref name="page"/> were the <see cref="Microsoft.Maui.Controls.NavigationPage.CurrentPage"/>.</returns>
		public static string GetBackButtonTitle(BindableObject page)
		{
			return page.GetValue((BindableProperty<string>)BackButtonTitleProperty);
		}

		/// <summary>Gets the accessibility label for the back button of the specified <paramref name="page"/>.</summary>
		/// <param name="page">The <see cref="Microsoft.Maui.Controls.Page"/> whose back-button's accessibility label is being requested.</param>
		/// <returns>The accessibility label read by screen readers for the back button, or <see langword="null"/> if not set.</returns>
		public static string GetBackButtonAccessibilityLabel(BindableObject page)
		{
			return page.GetValue((BindableProperty<string>)BackButtonAccessibilityLabelProperty);
		}

		/// <summary>Returns a value that indicates whether <paramref name="page"/> has a back button.</summary>
		/// <param name="page">The page parameter.</param>
		public static bool GetHasBackButton(Page page)
		{
			if (page == null)
				throw new ArgumentNullException(nameof(page));
			return page.GetValue((BindableProperty<bool>)HasBackButtonProperty);
		}

		/// <summary>Returns a value that indicates whether the <paramref name="page"/> has a navigation bar.</summary>
		/// <param name="page">The <see cref="Microsoft.Maui.Controls.Page"/> being queried.</param>
		/// <returns><see langword="true"/> if <paramref name="page"/> would display a navigation bar were it the <see cref="Microsoft.Maui.Controls.NavigationPage.CurrentPage"/>.</returns>
		public static bool GetHasNavigationBar(BindableObject page)
		{
			return page.GetValue((BindableProperty<bool>)HasNavigationBarProperty);
		}

		/// <param name="bindable">The bindable parameter.</param>
		public static ImageSource GetTitleIconImageSource(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<ImageSource>)TitleIconImageSourceProperty);
		}

		/// <summary>Returns the view to use as a title for the navigation page.</summary>
		/// <param name="bindable">The bindable object whose title view to get.</param>
		/// <returns>The view to use as a title for the navigation page.</returns>
		public static View GetTitleView(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<View>)TitleViewProperty);
		}

		/// <param name="bindable">The bindable parameter.</param>
		public static Color GetIconColor(BindableObject bindable)
		{
			if (bindable == null)
			{
				return null;
			}

			return bindable.GetValue((BindableProperty<Color>)IconColorProperty);
		}

		/// <summary>Asynchronously removes the top page from the navigation stack.</summary>
		/// <returns>A task that represents the asynchronous pop operation and contains the popped page.</returns>
		public Task<Page> PopAsync()
		{
			return PopAsync(true);
		}

		/// <summary>Asynchronously removes the top page from the navigation stack, with optional animation.</summary>
		/// <param name="animated">Whether to animate the transition.</param>
		/// <returns>A task that represents the asynchronous pop operation and contains the popped page.</returns>
		public async Task<Page> PopAsync(bool animated)
		{
			// If Navigation interactions are being handled by the MAUI APIs
			// this routes the call there instead of through old behavior
			if (Navigation is MauiNavigationImpl mvi && this is IStackNavigation)
			{
				return await mvi.PopAsync(animated);
			}

			var tcs = new TaskCompletionSource<bool>();
			try
			{
				if (CurrentNavigationTask != null && !CurrentNavigationTask.IsCompleted)
				{
					var oldTask = CurrentNavigationTask;
					CurrentNavigationTask = tcs.Task;
					await oldTask;
				}
				else
					CurrentNavigationTask = tcs.Task;

				var result = await (this as INavigationPageController).PopAsyncInner(animated, false);
				tcs.SetResult(true);
				return result;
			}
			catch (Exception e)
			{
				MauiLogger<NavigationPage>.Log(LogLevel.Warning, e, "");
				CurrentNavigationTask = null;
				tcs.SetCanceled();

				throw;
			}
		}

		public event EventHandler<NavigationEventArgs> Popped;

		public event EventHandler<NavigationEventArgs> PoppedToRoot;

		/// <summary>Asynchronously pops all pages from the navigation stack except the root page.</summary>
		/// <returns>A task that represents the asynchronous operation.</returns>
		public Task PopToRootAsync()
		{
			return PopToRootAsync(true);
		}

		/// <summary>Asynchronously pops all pages from the navigation stack except the root page, with optional animation.</summary>
		/// <param name="animated">Whether to animate the transition.</param>
		/// <returns>A task that represents the asynchronous operation.</returns>
		public async Task PopToRootAsync(bool animated)
		{
			// If Navigation interactions are being handled by the MAUI APIs
			// this routes the call there instead of through old behavior
			if (Navigation is MauiNavigationImpl mvi && this is IStackNavigation)
			{
				await mvi.PopToRootAsync(animated);
				return;
			}

			if (CurrentNavigationTask != null && !CurrentNavigationTask.IsCompleted)
			{
				var tcs = new TaskCompletionSource<bool>();
				Task oldTask = CurrentNavigationTask;
				CurrentNavigationTask = tcs.Task;
				await oldTask;

				await PopToRootAsyncInner(animated);
				tcs.SetResult(true);
				return;
			}

			Task result = PopToRootAsyncInner(animated);
			CurrentNavigationTask = result;
			await result;
		}

		/// <summary>Asynchronously pushes a page onto the navigation stack.</summary>
		/// <param name="page">The page to push onto the navigation stack.</param>
		/// <returns>A task that represents the asynchronous push operation.</returns>
		public Task PushAsync(Page page)
		{
			return PushAsync(page, true);
		}

		/// <summary>Asynchronously pushes a page onto the navigation stack, with optional animation.</summary>
		/// <param name="page">The page to push onto the navigation stack.</param>
		/// <param name="animated">Whether to animate the transition.</param>
		/// <returns>A task that represents the asynchronous push operation.</returns>
		public async Task PushAsync(Page page, bool animated)
		{
			// If Navigation interactions are being handled by the MAUI APIs
			// this routes the call there instead of through old behavior
			if (Navigation is MauiNavigationImpl mvi && this is IStackNavigation)
			{
				if (InternalChildren.Contains(page))
					return;

				await mvi.PushAsync(page, animated);
				return;
			}

			if (CurrentNavigationTask != null && !CurrentNavigationTask.IsCompleted)
			{
				var tcs = new TaskCompletionSource<bool>();
				Task oldTask = CurrentNavigationTask;
				CurrentNavigationTask = tcs.Task;
				await oldTask;

				await PushAsyncInner(page, animated);
				tcs.SetResult(true);
				return;
			}

			CurrentNavigationTask = PushAsyncInner(page, animated);
			await CurrentNavigationTask;
		}

		public event EventHandler<NavigationEventArgs> Pushed;

		/// <summary>Sets the title that appears on the back button for <paramref name="page"/>.</summary>
		/// <param name="page">The page parameter.</param>
		/// <param name="value">The value to set.</param>
		public static void SetBackButtonTitle(BindableObject page, string value)
		{
			page.SetValue((BindableProperty<string>)BackButtonTitleProperty, value);
		}

		/// <summary>Sets the accessibility label for the back button of <paramref name="page"/>, allowing the text read by screen readers to differ from the visible back button title.</summary>
		/// <param name="page">The page parameter.</param>
		/// <param name="value">The accessibility label value to set.</param>
		public static void SetBackButtonAccessibilityLabel(BindableObject page, string value)
		{
			page.SetValue((BindableProperty<string>)BackButtonAccessibilityLabelProperty, value);
		}

		/// <summary>Adds or removes a back button to <paramref name="page"/>, with optional animation.</summary>
		/// <param name="page">The page parameter.</param>
		/// <param name="value">The value to set.</param>
		public static void SetHasBackButton(Page page, bool value)
		{
			if (page == null)
				throw new ArgumentNullException(nameof(page));
			page.SetValue((BindableProperty<bool>)HasBackButtonProperty, value);
		}

		/// <summary>Sets a value that indicates whether or not this <see cref="Microsoft.Maui.Controls.NavigationPage"/> element has a navigation bar.</summary>
		/// <param name="page">The page parameter.</param>
		/// <param name="value">The value to set.</param>
		public static void SetHasNavigationBar(BindableObject page, bool value)
		{
			page.SetValue((BindableProperty<bool>)HasNavigationBarProperty, value);
		}

		/// <param name="bindable">The bindable parameter.</param>
		/// <param name="value">The value to set.</param>
		public static void SetTitleIconImageSource(BindableObject bindable, ImageSource value)
		{
			bindable.SetValue((BindableProperty<ImageSource>)TitleIconImageSourceProperty, value);
		}

		/// <summary>Sets the view to use as the title for the navigation page.</summary>
		/// <param name="bindable">The bindable object whose title to set.</param>
		/// <param name="value">The view to use.</param>
		public static void SetTitleView(BindableObject bindable, View value)
		{
			bindable.SetValue((BindableProperty<View>)TitleViewProperty, value);
		}

		/// <param name="bindable">The bindable parameter.</param>
		/// <param name="value">The value to set.</param>
		public static void SetIconColor(BindableObject bindable, Color value)
		{
			bindable.SetValue((BindableProperty<Color>)IconColorProperty, value);
		}

		private protected override Func<bool> CreatePageOnBackButtonPressed() => base.OnBackButtonPressed;

		private protected override bool OnFrameworkBackButtonPressed()
		{
			if (CurrentPage.SendBackButtonPressed())
				return true;

			if (NavigationPageController.StackDepth > 1)
			{
				SafePop();
				return true;
			}

			return base.OnFrameworkBackButtonPressed();
		}

		void SendNavigated(Page previousPage, NavigationType navigationType, Page destinationPage = null)
		{
			previousPage?.SendNavigatedFrom(new NavigatedFromEventArgs(destinationPage ?? CurrentPage, navigationType));
			(destinationPage ?? CurrentPage).SendNavigatedTo(new NavigatedToEventArgs(previousPage, navigationType));
		}

		void SendNavigating(NavigationType navigationType, Page navigatingFrom, Page destinationPage)
		{
			var fromPage = navigatingFrom ?? CurrentPage;
			var toPage = destinationPage;

			fromPage?.SendNavigatingFrom(new NavigatingFromEventArgs(toPage, navigationType));
		}


		void FireDisappearing(Page page)
		{
			if (HasAppeared)
				page?.SendDisappearing();
		}

		void FireAppearing(Page page)
		{
			// The page already appeared when it became the CurrentPage. If it isn't the CurrentPage anymore, its
			// Appearing handler started another navigation and it shouldn't appear a second time.
			if (HasAppeared && page is not null && page == CurrentPage)
				page.SendAppearing();
		}


		void RemoveFromInnerChildren(Element page)
		{
			InternalChildren.Remove(page);
		}

		void SafePop()
		{
			PopAsync(true).ContinueWith(t =>
			{
				if (t.IsFaulted)
					throw t.Exception;
			});
		}

		PlatformConfigurationRegistry<NavigationPage> _platformConfigurationRegistry;

		/// <inheritdoc/>
		public new IPlatformElementConfiguration<T, NavigationPage> On<T>() where T : IConfigPlatform
		{
			return (_platformConfigurationRegistry ??= new PlatformConfigurationRegistry<NavigationPage>(this)).On<T>();
		}

		// If the user is making overlapping navigation requests this is used to fire once all navigation 
		// events have been processed
		TaskCompletionSource<object> _allPendingNavigationCompletionSource;

		// This is used to process the currently active navigation request
		TaskCompletionSource<object> _currentNavigationCompletionSource;

		int _waitingCount = 0;
		NavigationPageToolbar _toolbar;
		readonly SemaphoreSlim SemaphoreSlim = new SemaphoreSlim(1, 1);

		partial void Init()
		{
			(this as IControlsVisualElement).WindowChanged += OnWindowChanged;
		}

		Thickness IView.Margin => Thickness.Zero;

		[Obsolete("Use ArrangeOverride instead")]
		protected override void LayoutChildren(double x, double y, double width, double height)
		{
			// We don't want forcelayout to call the legacy
			// Page.LayoutChildren code
		}

		void IStackNavigation.RequestNavigation(NavigationRequest eventArgs)
		{
			Handler?.Invoke(nameof(IStackNavigation.RequestNavigation), eventArgs);
		}

		// If a native navigation occurs then this syncs up the NavigationStack
		// with the new native Navigation Stack
		void IStackNavigation.NavigationFinished(IReadOnlyList<IView> newStack)
		{
			// If the user is performing multiple overlapping navigations then we don't want to sync the native stack to our xplat stack
			// We wait until we get to the end of the queue and then we sync up.
			// Otherwise intermediate results will wipe out the navigationstack
			if (_waitingCount <= 1)
			{
				SyncToNavigationStack(newStack);
				CurrentPage = (Page)newStack[newStack.Count - 1];
				RootPage = (Page)newStack[0];
				FindMyToolbar()?.Handler?.UpdateValue(nameof(IToolbar.BackButtonVisible));
			}

			var completionSource = _currentNavigationCompletionSource;
			CurrentNavigationTask = null;
			_currentNavigationCompletionSource = null;
			completionSource?.SetResult(null);
		}

		void SyncToNavigationStack(IReadOnlyList<IView> newStack)
		{
			for (int i = 0; i < newStack.Count; i++)
			{
				var element = (Element)newStack[i];

				if (InternalChildren.Count < i)
					InternalChildren.Add(element);
				else if (InternalChildren[i] != element)
				{
					int index = InternalChildren.IndexOf(element);
					if (index >= 0)
					{
						InternalChildren.Move(index, i);
					}
					else
					{
						InternalChildren.Insert(i, element);
					}
				}
			}

			while (InternalChildren.Count > newStack.Count)
			{
				InternalChildren.RemoveAt(InternalChildren.Count - 1);
			}
		}

#if IOS || MACCATALYST
		HashSet<Page> _pagesAddedDuringNavigation;

		void TrackQueuedPageAddition(Page page)
		{
			if (_currentNavigationCompletionSource is not null && Handler is NavigationViewHandler)
				(_pagesAddedDuringNavigation ??= new()).Add(page);
		}

		void ReconcileNativePopsInQueuedNavigation(IReadOnlyList<IView> poppedPages, Page nativeRoot, bool retainedNativeRoot)
		{
			// NavigationFinished preserves the speculative stack while requests are queued.
			// Remove only the pages that UIKit popped, not the queued requests' changes.
			if (_waitingCount <= 1)
				return;

			bool restoreNativeRoot = retainedNativeRoot && !InternalChildren.Contains(nativeRoot);
			for (int i = 0; i < poppedPages.Count; i++)
			{
				var poppedPage = (Page)poppedPages[i];
				// This page may have been removed and re-added since the active request took its snapshot.
				if (_pagesAddedDuringNavigation?.Contains(poppedPage) == true)
					continue;

				int index = restoreNativeRoot ? InternalChildren.IndexOf(poppedPage) : -1;
				if (index >= 0)
				{
					// Replace the popped page in place so queued inserts and pushes keep their order.
					InternalChildren.Insert(index, nativeRoot);
					restoreNativeRoot = false;
				}
				else if (InternalChildren.Count == 1 && InternalChildren[0] == poppedPage)
					InternalChildren.Insert(0, nativeRoot);

				RemoveFromInnerChildren(poppedPage);
			}

			if (restoreNativeRoot)
				InternalChildren.Insert(0, nativeRoot);

			if (RootPage != InternalChildren[0])
				RootPage = (Page)InternalChildren[0];
			if (!InternalChildren.Contains(CurrentPage))
				CurrentPage = (Page)InternalChildren[InternalChildren.Count - 1];
		}
#endif

		IView Content => this.CurrentPage;

		IReadOnlyList<IView> NavigationStack => this.Navigation.NavigationStack;


		static void OnCurrentPageChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (oldValue is Page oldPage)
				oldPage.SendDisappearing();

			if (newValue is Page newPage && ((NavigationPage)bindable).HasAppeared)
				newPage.SendAppearing();

			// Refresh Enabled on the predictive back callback when the active page changes.
			(((NavigationPage)bindable).Window as Window)?.NotifyNavigationStateChanged();
		}

		internal IToolbar FindMyToolbar()
		{
			if (this.Toolbar != null)
				return Toolbar;

			if (this.Window is null)
				return null;

			var rootPage = this.FindParentWith(x => (x is IWindow te || Window.Navigation.ModalStack.Contains(x)), true);
			if (this.FindParentWith(x => (x is IToolbarElement te && te.Toolbar != null), false) is IToolbarElement te)
			{
				// This means I'm inside a Modal Page so we shouldn't return the Toolbar from the window
				if (rootPage is not IWindow && te is IWindow)
					return null;

				return te.Toolbar;
			}

			return null;
		}

		void OnWindowChanged(object sender, EventArgs e)
		{
			// If this NavigationPage is removed from the window
			// Then we just invalidate the toolbar that this NavigationPage created
			if (this.Window is null)
			{
				if (_toolbar is not null)
				{
					if (_toolbar.Parent is Window w &&
						w.Toolbar == _toolbar)
					{
						w.Toolbar = null;
					}

					var flyoutPage = _toolbar.FindParentOfType<FlyoutPage>();
					if (flyoutPage is not null && flyoutPage.Toolbar == _toolbar)
					{
						flyoutPage.Toolbar = null;
					}

					// The root of a modal stack also receives the toolbar we created
					if (_toolbar.Parent is Page page && page.Toolbar == _toolbar)
					{
						page.Toolbar = null;
					}

					_toolbar.Disconnect();
					_toolbar = null;
				}

				return;
			}

			// Update the Container level Toolbar with my Toolbar information
			if (FindMyToolbar() is not NavigationPageToolbar)
			{
				// If the root is a FlyoutPage then we set the toolbar on the flyout page
				var flyoutPage = this.FindParentOfType<FlyoutPage>();

				if (flyoutPage != null && flyoutPage.Parent is IWindow)
				{
					_toolbar = new NavigationPageToolbar(flyoutPage, flyoutPage);
					flyoutPage.Toolbar = _toolbar;
				}
				// Is the root a modal page?
				else
				{
					// Is the root the window or is this part of a modal stack
					Element toolbarRoot;

					var parentPages = this.GetParentPages();
					parentPages.Insert(0, this);
					var topLevelPage = parentPages[parentPages.Count - 1];

					// Is my top parent page the root page on the window?
					// If so then we set the toolbar on the window
					if (Window.Page == topLevelPage)
					{
						toolbarRoot = Window;
					}
					else
					{
						// This means the page is a modal page so we set the toolbar on the top level page
						// of the modal
						toolbarRoot = topLevelPage;
					}

					if (toolbarRoot is Window w)
					{
						_toolbar = new NavigationPageToolbar(w, w.Page);
						w.Toolbar = _toolbar;
					}
					else if (toolbarRoot is Page p)
					{
						_toolbar = new NavigationPageToolbar(p, p);
						p.Toolbar = _toolbar;
					}
				}
			}
		}

#if IOS || MACCATALYST
		/// <summary>
		/// Set this AppContext switch to true before creating a NavigationPage to retain
		/// platform-driven Loaded timing instead of queueing native redirects started from Loaded.
		/// </summary>
		internal const string UseLegacyNavigationPageLoadedTimingSwitch = "Microsoft.Maui.Controls.UseLegacyNavigationPageLoadedTiming";
#endif

		async Task SendHandlerUpdateAsync(
			bool animated,
			Action processStackChanges,
			Action firePostNavigatingEvents,
			Action<Page> fireNavigatedEvents)
		{
			if (!_setForMaui || this.IsShimmed())
			{
				return;
			}

			processStackChanges?.Invoke();

			if (Handler == null)
			{
				return;
			}

			Page loadedDestination = null;
			try
			{
				Interlocked.Increment(ref _waitingCount);

				// Wait for pending navigation tasks to finish
				await SemaphoreSlim.WaitAsync();

				// If our handler was removed while waiting then don't do anything
				if (Handler != null)
				{
#if WINDOWS
					// WinUI completes navigation inside Loaded; avoid running window closure or
					// another navigation inline in that native callback.
					var currentNavRequestTaskSource = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
#else
					var currentNavRequestTaskSource = new TaskCompletionSource<object>();
#endif
					_allPendingNavigationCompletionSource ??= new TaskCompletionSource<object>();

					if (CurrentNavigationTask == null)
					{
						CurrentNavigationTask = _allPendingNavigationCompletionSource.Task;
					}
					else if (CurrentNavigationTask != _allPendingNavigationCompletionSource.Task)
					{
						throw new InvalidOperationException("Pending Navigations still processing");
					}

					_currentNavigationCompletionSource = currentNavRequestTaskSource;

					// We create a new list to send to the handler because the structure backing 
					// The Navigation stack isn't immutable
					var immutableNavigationStack = new List<IView>(NavigationStack);
					firePostNavigatingEvents?.Invoke();

					// Create the request for the handler
					var request = new NavigationRequest(immutableNavigationStack, animated);
					((IStackNavigation)this).RequestNavigation(request);

					// Wait for the handler to finish processing the navigation
					// This task completes once the handler calls INavigationView.Finished
					await currentNavRequestTaskSource.Task;

#if IOS || MACCATALYST
					if (fireNavigatedEvents is not null && Handler is NavigationViewHandler &&
						CurrentPage is Page destinationPage && ReferenceEquals(destinationPage, immutableNavigationStack[^1]) &&
						destinationPage.HasPendingPlatformLoadedEvent &&
						!(AppContext.TryGetSwitch(UseLegacyNavigationPageLoadedTimingSwitch, out var useLegacyLoadedTiming) && useLegacyLoadedTiming))
					{
						// Pin the destination before Loaded can change CurrentPage. Native navigation
						// from Loaded waits for the semaphore; the compatibility switch leaves Loaded
						// to the platform watcher, which can run after NavigatedTo.
						loadedDestination = destinationPage;
						destinationPage.RefreshPlatformLoadedStatus();
					}
#endif
				}
			}
			finally
			{
#if IOS || MACCATALYST
				_pagesAddedDuringNavigation = null;
#endif
				if (Interlocked.Decrement(ref _waitingCount) == 0)
				{
					_allPendingNavigationCompletionSource.SetResult(new object());
					_allPendingNavigationCompletionSource = null;
				}

				SemaphoreSlim.Release();
			}

			// Invoke navigation callbacks after releasing the semaphore so they can navigate again.
			fireNavigatedEvents?.Invoke(loadedDestination);
		}

		private protected override void OnHandlerChangedCore()
		{
			base.OnHandlerChangedCore();

#if IOS || MACCATALYST
			// On iOS/MacCatalyst, enable handler-based navigation (MauiNavigationImpl)
			// when NavigationViewHandler connects. Constructor defaults to legacy
			// NavigationImpl on these platforms to support renderer fallback.
			if (Handler is NavigationViewHandler && !_setForMaui)
			{
				UseHandlerNavigation();
				// The legacy NavigationImpl may have set CurrentNavigationTask (e.g. PushAsync
				// in a subclass constructor). Clear it so SendHandlerUpdateAsync can take over.
				CurrentNavigationTask = null;
			}
#endif

			if (Navigation is MauiNavigationImpl && InternalChildren.Count > 0)
			{
				var navStack = Navigation.NavigationStack;
				var visiblePage = Navigation.NavigationStack[NavigationStack.Count - 1];
				RootPage = navStack[0];
				CurrentPage = visiblePage;

				var navigationType = DetermineNavigationType();

				// On iOS, ShouldDeferNavigatedTo sets defer=true when Inner is null.
				// When deferred, SendNavigated is skipped here and fired later from
				// OnControllerAppeared (ViewDidAppear) via FireDeferredNavigatedTo.
				bool deferNavigatedTo = false;
				ShouldDeferNavigatedTo(ref deferNavigatedTo);

				SendHandlerUpdateAsync(false, null,
				() =>
				{
					FireAppearing(CurrentPage);
				},
				deferNavigatedTo ? null : destinationPage =>
				{
					// This initial navigation is for visiblePage. A navigation started meanwhile (a push made right after
					// the handler connected) has already made another page current and sends that page's NavigatedTo
					// itself, once its own navigation completes; reading CurrentPage here would raise it early instead.
					if (ReferenceEquals(CurrentPage, visiblePage))
					{
						SendNavigated(null, navigationType);
					}
				})
				.FireAndForget(Handler);
			}

			// If the handler is disconnected and we're still waiting for updates from the handler
			// Just complete any waits
			if (Handler is null && _waitingCount > 0)
			{
				((IStackNavigation)this).NavigationFinished(this.NavigationStack);
			}

			if (Handler is null)
			{
				OnHandlerDisconnected();
			}
		}

		NavigationType DetermineNavigationType()
		{
			var parentPages = this.GetParentPages();

			bool hasTabOrFlyout = parentPages.Any(page => page is FlyoutPage or TabbedPage);

			if (hasTabOrFlyout)
			{
				return NavigationType.Replace;
			}

			return NavigationType.Push;
		}

		// Once we get all platforms over to the new APIs
		// we can just delete all the code inside NavigationPage.cs that fires "requested" events
		class MauiNavigationImpl : NavigationProxy
		{
			readonly Lazy<ReadOnlyCastingList<Page, Element>> _castingList;

			public MauiNavigationImpl(NavigationPage owner)
			{
				Owner = owner;
				_castingList = new Lazy<ReadOnlyCastingList<Page, Element>>(() => new ReadOnlyCastingList<Page, Element>(Owner.InternalChildren));
			}

			NavigationPage Owner { get; }

			protected override IReadOnlyList<Page> GetNavigationStack()
			{
				return _castingList.Value;
			}

			protected override void OnInsertPageBefore(Page page, Page before)
			{
				if (page == null)
					throw new ArgumentNullException($"{nameof(page)} cannot be null.");

				if (before == null)
					throw new ArgumentNullException($"{nameof(before)} cannot be null.");

				if (!Owner.InternalChildren.Contains(before))
					throw new ArgumentException($"{nameof(before)} must be a child of the NavigationPage", nameof(before));

				if (Owner.InternalChildren.Contains(page))
					throw new ArgumentException("Cannot insert page which is already in the navigation stack");


				Owner.SendHandlerUpdateAsync(false,
					() =>
					{
						Owner.NavigationType = NavigationType.Insert;
						int index = Owner.InternalChildren.IndexOf(before);
#if IOS || MACCATALYST
						Owner.TrackQueuedPageAddition(page);
#endif
						Owner.InternalChildren.Insert(index, page);

						if (index == 0)
							Owner.RootPage = page;
					},
					() =>
					{
					},
					_ =>
					{
						//// If no other pending operations happen
						//// Then update the toolbar to match
						//// the current navigation stack
						//if (Owner._waitingCount == 0)
						//	Owner.UpdateToolbar();
						// InsertPageBefore changes the stack depth without triggering SendNavigated,
						// so refresh the predictive back callback here.
						(Owner.Window as Window)?.NotifyNavigationStateChanged();
					}).FireAndForget(Owner.Handler);
			}

			protected async override Task<Page> OnPopAsync(bool animated)
			{
				if (Owner.InternalChildren.Count == 1)
				{
					return null;
				}

				var currentPage = NavigationStack[NavigationStack.Count - 1];
				var newCurrentPage = NavigationStack[NavigationStack.Count - 2];

				await Owner.SendHandlerUpdateAsync(animated,
					() =>
					{
						Owner.SendNavigating(NavigationType.Pop, currentPage, newCurrentPage);
						Owner.FireDisappearing(currentPage);
						Owner.RemoveFromInnerChildren(currentPage);
						Owner.CurrentPage = newCurrentPage;
						if (currentPage.TitleView != null)
						{
							currentPage.RemoveLogicalChild(currentPage.TitleView);
						}
					},
					() =>
					{
						Owner.FireAppearing(newCurrentPage);
					},
					destinationPage =>
					{
						Owner.SendNavigated(currentPage, NavigationType.Pop, destinationPage);
						Owner?.Popped?.Invoke(Owner, new NavigationEventArgs(currentPage));
					});

				return currentPage;
			}

			protected override Task OnPopToRootAsync(bool animated)
			{
				if (NavigationStack.Count == 1)
					return Task.CompletedTask;

				Page previousPage = Owner.CurrentPage;
				Page newPage = Owner.RootPage;
				List<Page> pagesToRemove = new List<Page>();

				return Owner.SendHandlerUpdateAsync(animated,
					() =>
					{
						Owner.SendNavigating(NavigationType.PopToRoot, previousPage, newPage);
						Owner.FireDisappearing(previousPage);
						var lastIndex = NavigationStack.Count - 1;
						while (lastIndex > 0)
						{
							var page = (Page)NavigationStack[lastIndex];
							Owner.RemoveFromInnerChildren(page);
							lastIndex = NavigationStack.Count - 1;
							pagesToRemove.Insert(0, page);
						}
						Owner.CurrentPage = newPage;
					},
					() =>
					{
						Owner.FireAppearing(newPage);
					},
					destinationPage =>
					{
						Owner.SendNavigated(previousPage, NavigationType.PopToRoot, destinationPage);
						Owner?.PoppedToRoot?.Invoke(Owner, new PoppedToRootEventArgs(newPage, pagesToRemove));
					});
			}

			protected override Task OnPushAsync(Page root, bool animated)
			{
				if (Owner.InternalChildren.Contains(root))
					return Task.CompletedTask;

				var navigationType = Owner.DetermineNavigationType();
				var previousPage = Owner.CurrentPage;

				return Owner.SendHandlerUpdateAsync(animated,
					() =>
					{
						Owner.NavigationType = navigationType;
						// Move the SendNavigating here so that it's fired prior to the stack being modified
						// This ensures consistent event ordering across all platforms (iOS, Catalyst, Android, Windows)
						Owner.SendNavigating(navigationType, previousPage, root);
#if IOS || MACCATALYST
						Owner.TrackQueuedPageAddition(root);
#endif
						Owner.PushPage(root);
					},
					() =>
					{
						Owner.FireDisappearing(previousPage);
						Owner.FireAppearing(root);
					},
					destinationPage =>
					{
						Owner.SendNavigated(previousPage, navigationType, destinationPage);
						Owner?.Pushed?.Invoke(Owner, new NavigationEventArgs(root));
					});
			}

			protected override void OnRemovePage(Page page)
			{
				if (page == null)
					throw new ArgumentNullException($"{nameof(page)} cannot be null.");

				if (page == Owner.CurrentPage && Owner.CurrentPage == Owner.RootPage)
					throw new InvalidOperationException("Cannot remove root page when it is also the currently displayed page.");

				if (page == Owner.CurrentPage)
				{
					MauiLogger<NavigationPage>.Log(LogLevel.Warning, "RemovePage called for CurrentPage object. This can result in undesired behavior, consider calling PopAsync instead.");
					PopAsync();
					return;
				}

				if (!Owner.InternalChildren.Contains(page))
					throw new ArgumentException("Page to remove must be contained on this Navigation Page");

#if IOS || MACCATALYST
				bool deferDisconnect = page == Owner.RootPage && Owner.Handler is NavigationViewHandler;
#endif
				var removal = Owner.SendHandlerUpdateAsync(false,
					() =>
					{
						Owner.NavigationType = NavigationType.Remove;
						Owner.RemoveFromInnerChildren(page);

						// Disconnect handlers for the removed non-visible page.
						// Note: When the current page is removed, PopAsync() is called instead.
#if IOS || MACCATALYST
						if (!deferDisconnect)
#endif
						page?.DisconnectHandlers();

						if (Owner.RootPage == page)
							Owner.RootPage = (Page)Owner.InternalChildren[0];
					},
					() =>
					{
					},
					_ =>
					{
						//// If no other pending operations happen
						//// Then update the toolbar to match
						//// the current navigation stack
						//if (Owner._waitingCount == 0)
						//	Owner.UpdateToolbar();
						// RemovePage changes the stack depth without triggering SendNavigated,
						// so refresh the predictive back callback here.
						(Owner.Window as Window)?.NotifyNavigationStateChanged();
					}).FireAndForget(Owner.Handler);
			}
		}
	}
}
