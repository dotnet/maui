#nullable disable
using System;
using System.ComponentModel;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using AndroidX.DrawerLayout.Widget;
using AndroidX.RecyclerView.Widget;
using Google.Android.Material.AppBar;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Layouts;
using AView = Android.Views.View;
using LP = Android.Views.ViewGroup.LayoutParams;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	public class ShellFlyoutTemplatedContentRenderer : Java.Lang.Object, IShellFlyoutContentRenderer
		, AppBarLayout.IOnOffsetChangedListener
	{
		#region IShellFlyoutContentView

		public AView AndroidView => _rootView;

		#endregion IShellFlyoutContentView

		IShellContext _shellContext;
		bool _disposed;
		HeaderContainer _headerView;
		FrameLayout _headerFrameLayout;
		ViewGroup _rootView;
		Drawable _defaultBackgroundColor;
		ImageView _bgImage;
		AppBarLayout _appBar;
		AView _flyoutContentView;
		ShellViewRenderer _contentView;
		View _flyoutHeader;
		View _flyoutFooter;
		ContainerView _footerView;
		int _actionBarHeight;
		int _flyoutHeight;
		int _flyoutWidth;
		protected IMauiContext MauiContext => _shellContext.Shell.Handler.MauiContext;
		bool _initialLayoutChangeFired;
		IFlyoutView FlyoutView => _shellContext?.Shell;
		protected IShellContext ShellContext => _shellContext;
		protected AView FooterView => _footerView?.PlatformView;
		protected AView View => _rootView;

		// While true, the header, footer, background and flyout items are not built.
		// They're built by EnsureContentLoaded when the drawer starts moving or is shown.
		bool _isContentDeferred;
		DrawerLayout _drawerLayout;

		public ShellFlyoutTemplatedContentRenderer(IShellContext shellContext)
			: this(shellContext, deferContentUntilShown: false)
		{
		}

		internal ShellFlyoutTemplatedContentRenderer(IShellContext shellContext, bool deferContentUntilShown)
		{
			_shellContext = shellContext;
			_isContentDeferred = deferContentUntilShown;
			_drawerLayout = _shellContext.CurrentDrawerLayout;
			_drawerLayout.DrawerStateChanged += OnFlyoutStateChanging;
			LoadView(shellContext);
		}

		internal bool IsContentDeferred => _isContentDeferred;

		void OnFlyoutStateChanging(object sender, AndroidX.DrawerLayout.Widget.DrawerLayout.DrawerStateChangedEventArgs e)
		{
			if (e.NewState != DrawerLayout.StateIdle && _shellContext is not null)
			{
				// The drawer reports Dragging or Settling before it reports the first slide offset,
				// so the content is ready before any of the drawer becomes visible.
				if (_isContentDeferred)
					EnsureContentLoaded();
				else if (_flyoutContentView == null)
					UpdateFlyoutContent();

				UnsubscribeFromDrawerStateChanged();
			}
		}

		/// <summary>
		/// Builds the deferred header, footer, background and flyout items.
		/// </summary>
		internal void EnsureContentLoaded()
		{
			if (!_isContentDeferred || _disposed || !_rootView.IsAlive())
				return;

			_isContentDeferred = false;
			UnsubscribeFromDrawerStateChanged();

			if (View is ShellFlyoutLayout deferredLayout)
				deferredLayout.LayoutChanging -= OnDeferredFlyoutLayout;

			UpdateFlyoutHeader();
			UpdateFlyoutBackground();
			UpdateFlyoutContent();

			// Creates the footer now if the closed drawer has been measured already. Otherwise
			// it's created after the first layout pass, because views added during a layout
			// pass aren't laid out until something else requests a layout.
			OnFlyoutViewLayoutChanging();

			if (View?.MeasuredWidth > 0 && View is ShellFlyoutLayout sfl)
				sfl.LayoutChanging += OnFlyoutViewLayoutChanging;
			else
				ListenForInitialLayout();
		}

		// DrawerLayout.OpenDrawer before the first layout marks the drawer open without raising
		// DrawerStateChanged or DrawerOpened, so check whether the drawer is visible on layout.
		void OnDeferredFlyoutLayout()
		{
			if (_isContentDeferred &&
				View is AView view &&
				view.Parent is DrawerLayout drawerLayout &&
				drawerLayout.IsDrawerVisible(view))
			{
				// Views added during this layout pass wouldn't be laid out until the next one
				view.Post(EnsureContentLoaded);
			}
		}

		void UnsubscribeFromDrawerStateChanged()
		{
			if (_drawerLayout.IsAlive())
				_drawerLayout.DrawerStateChanged -= OnFlyoutStateChanging;

			_drawerLayout = null;
		}

		// Temporary workaround:
		// Android 15 / API 36 removed the prior opt‑out path for edge‑to‑edge
		// (legacy "edge to edge ignore" + decor fitting). This placeholder exists
		// so we can keep apps from regressing (content accidentally covered by
		// system bars) until a proper, unified edge‑to‑edge + system bar inset
		// configuration API is implemented in MAUI.
		//
		// NOTE:
		// - Keep this minimal.
		// - Will be replaced by the planned comprehensive window insets solution.
		// - Do not extend; add new logic to the forthcoming implementation instead.
		internal class ShellFlyoutWindowInsetListener : MauiWindowInsetListener
		{
			public override WindowInsetsCompat OnApplyWindowInsets(AView v, WindowInsetsCompat insets)
			{
				if (insets == null || v == null)
					return insets;

				if (v is CoordinatorLayout)
				{
					// Apply all system bar and display-cutout insets as padding so flyout
					// content (including the footer) stays within the safe area on all edges.
					var systemBars = insets.GetInsets(WindowInsetsCompat.Type.SystemBars());
					var displayCutout = insets.GetInsets(WindowInsetsCompat.Type.DisplayCutout());
					var leftInset = Math.Max(systemBars?.Left ?? 0, displayCutout?.Left ?? 0);
					var topInset = Math.Max(systemBars?.Top ?? 0, displayCutout?.Top ?? 0);
					var rightInset = Math.Max(systemBars?.Right ?? 0, displayCutout?.Right ?? 0);
					var bottomInset = Math.Max(systemBars?.Bottom ?? 0, displayCutout?.Bottom ?? 0);

					// Only apply bottom padding if the view's bottom actually extends into
					// the bottom safe area zone. If the view is fully above the safe area
					// boundary, there is no overlap and no padding is needed.
					if (bottomInset > 0 && v.Height > 0)
					{
						var location = new int[2];
						v.GetLocationOnScreen(location);
						var viewBottom = location[1] + v.Height;

						var windowManager = v.Context?.GetSystemService(Context.WindowService) as IWindowManager;
						if (windowManager?.DefaultDisplay is not null)
						{
							var realMetrics = new global::Android.Util.DisplayMetrics();
#pragma warning disable CA1422 // Display.GetRealMetrics is obsolete on API 31+, but we need the full physical screen size
							windowManager.DefaultDisplay.GetRealMetrics(realMetrics);
#pragma warning restore CA1422
							var screenHeight = realMetrics.HeightPixels;

							// View does not reach the bottom safe area zone — no bottom padding needed
							if (viewBottom <= screenHeight - bottomInset)
								bottomInset = 0;
						}
					}

					v.SetPadding(leftInset, topInset, rightInset, bottomInset);
					return WindowInsetsCompat.Consumed;
				}


				return base.OnApplyWindowInsets(v, insets);
			}
		}

		protected virtual void LoadView(IShellContext shellContext)
		{
			var context = shellContext.AndroidContext;
			var layoutInflator = shellContext.Shell.FindMauiContext().GetLayoutInflater();
			var coordinator = (ViewGroup)layoutInflator.Inflate(Controls.Resource.Layout.flyoutcontent, null);

			_appBar = coordinator.FindViewById<AppBarLayout>(Controls.Resource.Id.flyoutcontent_appbar);

			(_appBar.LayoutParameters as CoordinatorLayout.LayoutParams)
				.Behavior = new AppBarLayout.Behavior();

			_rootView = coordinator as ViewGroup;

			_appBar.AddOnOffsetChangedListener(this);

			_actionBarHeight = context.GetActionBarHeight();

			UpdateFlyoutHeader();

			var metrics = context.Resources.DisplayMetrics;
			var width = Math.Min(metrics.WidthPixels, metrics.HeightPixels);

			width -= _actionBarHeight;

			coordinator.LayoutParameters = new LP(width, LP.MatchParent);

			_bgImage = new ImageView(context)
			{
				LayoutParameters = new LP(coordinator.LayoutParameters)
			};

			MauiWindowInsetListener.SetupViewWithLocalListener(coordinator, new ShellFlyoutWindowInsetListener());

			UpdateFlyoutHeaderBehavior();

			_shellContext.Shell.PropertyChanged += OnShellPropertyChanged;

			UpdateFlyoutBackground();

			UpdateVerticalScrollMode();

			UpdateFlyoutFooter();

			if (_isContentDeferred)
			{
				if (View is ShellFlyoutLayout deferredLayout)
					deferredLayout.LayoutChanging += OnDeferredFlyoutLayout;

				return;
			}

			if (FlyoutView.FlyoutBehavior == FlyoutBehavior.Locked)
				OnFlyoutViewLayoutChanging();

			ListenForInitialLayout();
		}

		void ListenForInitialLayout()
		{
			if (View is ShellFlyoutLayout sfl)
			{
				// The purpose of this code is to load the flyout content after
				// the details content is visible.
				// Loading the Recycler View the first time is expensive
				// so we want to delay loading to the latest possible point in time so
				// it doesn't delay initial startup.
				GenericGlobalLayoutListener ggll = null;
				ggll = new GenericGlobalLayoutListener(InitialLoad, sfl);

				void InitialLoad(GenericGlobalLayoutListener listener, AView view)
				{
					// This means the handler was disconnected before the flyout was loaded
					if (_shellContext?.Shell is null)
					{
						listener.Invalidate();
						sfl.LayoutChanging -= OnFlyoutViewLayoutChanging;
						return;
					}

					OnFlyoutViewLayoutChanging();

					if (_flyoutContentView == null || ggll == null)
						return;

					ggll = null;
					listener.Invalidate();
					sfl.LayoutChanging += OnFlyoutViewLayoutChanging;
				}
			}
		}

		void OnFlyoutHeaderMeasureInvalidated(object sender, EventArgs e)
		{
			if (_headerView != null)
				UpdateFlyoutHeaderBehavior();
		}

		protected void OnElementSelected(Element element)
		{
			((IShellController)_shellContext.Shell).OnFlyoutItemSelected(element);
		}

		protected virtual void OnShellPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			// When using the new ShellHandler (not the compatibility ShellRenderer),
			// all these properties are already handled by the handler's property mapper.
			// Responding to PropertyChanged here would cause double updates.
			if (_shellContext.Shell.Handler is Handlers.ShellHandler)
			{
				return;
			}

			if (e.PropertyName == Shell.FlyoutHeaderBehaviorProperty.PropertyName)
			{
				UpdateFlyoutHeaderBehavior();
			}
			else if (e.IsOneOf(
				Shell.FlyoutBackgroundColorProperty,
				Shell.FlyoutBackgroundProperty,
				Shell.FlyoutBackgroundImageProperty,
				Shell.FlyoutBackgroundImageAspectProperty))
			{
				UpdateFlyoutBackground();
			}
			else if (e.Is(Shell.FlyoutVerticalScrollModeProperty))
			{
				UpdateVerticalScrollMode();
			}
			else if (e.IsOneOf(
				Shell.FlyoutHeaderProperty,
				Shell.FlyoutHeaderTemplateProperty))
			{
				UpdateFlyoutHeader();
			}
			else if (e.IsOneOf(
				Shell.FlyoutFooterProperty,
				Shell.FlyoutFooterTemplateProperty))
			{
				UpdateFlyoutFooter();
			}
			else if (e.IsOneOf(
				Shell.FlyoutContentProperty,
				Shell.FlyoutContentTemplateProperty))
			{
				UpdateFlyoutContent();
			}
		}

		public virtual void UpdateFlyoutContent()
		{
			if (_isContentDeferred || !_rootView.IsAlive())
				return;

			var index = 0;
			if (_flyoutContentView != null)
			{
				index = _rootView.IndexOfChild(_flyoutContentView);
				_rootView.RemoveView(_flyoutContentView);
			}

			_flyoutContentView = CreateFlyoutContent(_rootView);
			if (_flyoutContentView == null)
				return;

			_rootView.AddView(_flyoutContentView, index);
			UpdateContentPadding();
			UpdateVerticalScrollMode();
		}


		void DisconnectRecyclerView()
		{
			if (_flyoutContentView.IsAlive() &&
				_flyoutContentView is RecyclerViewContainer rvc &&
				rvc.GetAdapter() is ShellFlyoutRecyclerAdapter sfra)
			{
				sfra.Disconnect();
			}
		}

		AView CreateFlyoutContent(ViewGroup rootView)
		{
			_rootView = rootView;
			if (_contentView != null)
			{
				var oldContentView = _contentView;
				_contentView = null;
				oldContentView.View = null;
			}

			DisconnectRecyclerView();

			var content = ((IShellController)ShellContext.Shell).FlyoutContent;
			if (content == null)
			{
				var lp = new CoordinatorLayout.LayoutParams(CoordinatorLayout.LayoutParams.MatchParent, CoordinatorLayout.LayoutParams.MatchParent);
				lp.Behavior = new AppBarLayout.ScrollingViewBehavior();
				var context = ShellContext.AndroidContext;
				var recyclerView = new RecyclerViewContainer(context)
				{
					LayoutParameters = lp
				};

				recyclerView.SetAdapter(new ShellFlyoutRecyclerAdapter(ShellContext, OnElementSelected));

				return recyclerView;
			}

			_contentView = new ShellViewRenderer(ShellContext.AndroidContext, content, MauiContext);

			_contentView.PlatformView.LayoutParameters = new CoordinatorLayout.LayoutParams(LP.MatchParent, LP.MatchParent)
			{
				Behavior = new AppBarLayout.ScrollingViewBehavior()
			};

			return _contentView.PlatformView;
		}

		public virtual void UpdateFlyoutHeader()
		{
			if (_isContentDeferred)
				return;

			if (_headerView != null)
			{
				_headerView.LayoutChange -= OnHeaderViewLayoutChange;
				var oldHeaderView = _headerView;
				_headerView = null;
				_appBar.RemoveView(_headerFrameLayout);
				_headerFrameLayout.RemoveView(oldHeaderView);
				oldHeaderView.Dispose();
			}

			_flyoutHeader?.MeasureInvalidated -= OnFlyoutHeaderMeasureInvalidated;

			_flyoutHeader = ((IShellController)_shellContext.Shell).FlyoutHeader;
			if (_flyoutHeader != null)
			{
				_flyoutHeader.MeasureInvalidated += OnFlyoutHeaderMeasureInvalidated;

				_headerFrameLayout ??= new FrameLayout(_rootView.Context);

				_headerView = new HeaderContainer(_rootView.Context, _flyoutHeader, MauiContext)
				{
					MatchWidth = true
				};

				_headerView.LayoutChange += OnHeaderViewLayoutChange;

				_headerFrameLayout.LayoutParameters = new AppBarLayout.LayoutParams(LP.MatchParent, LP.WrapContent)
				{
					ScrollFlags = AppBarLayout.LayoutParams.ScrollFlagScroll
				};

				_headerFrameLayout.AddView(_headerView);
				_appBar.AddView(_headerFrameLayout);

				UpdateFlyoutHeaderBehavior();
			}

			UpdateContentPadding();
		}

		void OnHeaderViewLayoutChange(object sender, AView.LayoutChangeEventArgs e)
		{
			// If the flyoutheader/footer have changed size then we need to 
			// remeasure the flyout content
			UpdateContentPadding();
		}

		public virtual void UpdateFlyoutFooter()
		{
			if (_isContentDeferred)
				return;

			if (_footerView != null)
			{
				_footerView.LayoutChange -= OnFooterViewLayoutChange;
				var oldFooterView = _footerView;
				_rootView.RemoveView(_footerView);
				_footerView = null;
				oldFooterView.View = null;
			}

			_flyoutFooter = ((IShellController)_shellContext.Shell).FlyoutFooter;

			if (_flyoutFooter is null)
			{
				UpdateContentPadding();
				return;
			}

			if (_flyoutWidth == 0)
				return;

			_footerView = new ContainerView(_shellContext.AndroidContext, _flyoutFooter, MauiContext)
			{
				MatchWidth = true
			};

			_footerView.LayoutChange += OnFooterViewLayoutChange;

			var footerViewLP = new CoordinatorLayout.LayoutParams(0, 0)
			{
				Gravity = (int)(GravityFlags.Bottom | GravityFlags.End)
			};

			UpdateFooterLayout(footerViewLP);
			_rootView.AddView(_footerView, footerViewLP);

			UpdateContentPadding();
		}

		void OnFooterViewLayoutChange(object sender, AView.LayoutChangeEventArgs e)
		{
			if (e.Bottom - e.Top == e.OldBottom - e.OldTop)
				return;

			if (UpdateContentPadding() &&
				(_flyoutContentView ?? _contentView?.PlatformView) is AView contentView)
			{
				// A direct RequestLayout during layout can be cleared by the current pass.
				PlatformInterop.RequestLayoutIfNeeded(contentView);
			}
		}

		void UpdateFooterLayout()
		{
			if (_flyoutWidth == 0 || _footerView == null)
			{
				return;
			}

			if (_footerView?.LayoutParameters is CoordinatorLayout.LayoutParams cl)
				UpdateFooterLayout(cl);
		}

		void UpdateFooterLayout(CoordinatorLayout.LayoutParams cl)
		{
			// Use MatchParent so the footer width is bounded by the parent's content
			// area, which already has left/right safe-area insets applied as padding.
			cl.Width = LP.MatchParent;
			cl.Height = MeasureSpecMode.Unspecified.MakeMeasureSpec(0);
		}

		int GetFooterViewTotalHeight()
		{
			var margin = Thickness.Zero;
			var measuredHeight = (FooterView?.MeasuredHeight ?? 0);
			if (_footerView?.View != null)
				margin = _footerView.View.Margin;

			return measuredHeight + (int)(_rootView.Context.ToPixels(margin.VerticalThickness));
		}

		bool UpdateContentPadding()
		{
			bool returnValue = false;
			var flyoutView = _flyoutContentView ?? _contentView?.PlatformView;

			if (flyoutView?.LayoutParameters is ViewGroup.MarginLayoutParams cl)
			{
				var viewMargin = _contentView?.View?.Margin ?? Thickness.Zero;
				var bottomOffset = GetFooterViewTotalHeight() + (int)_rootView.Context.ToPixels(viewMargin.Bottom);
				var headerViewHeight = _headerView?.MeasuredHeight ?? 0;

				// If the ScrollFlag on the LayoutParams are not set to zero than the content will automatically offset
				// By the height of the action bar so we can subtract that out of how much margin needs to be applied
				// to make room for the footer.
				//
				// The Flyout Content is already going to be offset by the app bar height
				// so we don't need to add that to the bottom margin
				if (headerViewHeight > 0 &&
					_headerFrameLayout?.LayoutParameters is AppBarLayout.LayoutParams alp &&
					alp.ScrollFlags != 0)
				{
					bottomOffset += _headerView?.MeasuredHeight ?? 0;

					var headerViewMinHeight = _headerView?.MinimumHeight ?? 0;
					if (bottomOffset > headerViewMinHeight)
						bottomOffset -= headerViewMinHeight;
				}

				if (cl.BottomMargin != bottomOffset)
				{
					cl.BottomMargin = bottomOffset;
					returnValue = true;
				}

				// MauiScrollView already reserves the footer space through its bottom margin.
				// Adding the same offset as padding creates an extra gap at the end of scrolling.
				// Other scrolling views, including the default RecyclerView, still need padding.
				if (flyoutView is not MauiScrollView &&
					flyoutView is AndroidX.Core.View.IScrollingView &&
					flyoutView is ViewGroup vg)
				{
					if (vg.PaddingBottom != bottomOffset)
					{
						vg.SetPadding(0, 0, 0, bottomOffset);
						returnValue = true;
					}

					vg.SetClipToPadding(false);
				}

				// Set the XPLAT frame to the measured size of the platform
				// and propagate any margins set
				if (_contentView?.PlatformView != null)
				{
					SetContentViewFrame();

					cl.LeftMargin = (int)_rootView.Context.ToPixels(viewMargin.Left);
					cl.TopMargin = (int)_rootView.Context.ToPixels(viewMargin.Top);
					cl.RightMargin = (int)_rootView.Context.ToPixels(viewMargin.Right);
					// bottom margin is set by the code above this
				}

			}

			return returnValue;
		}

		void SetContentViewFrame()
		{
			var dpWidth = _rootView.Context.FromPixels(_contentView.PlatformView.MeasuredWidth);
			var dpHeight = _rootView.Context.FromPixels(_contentView.PlatformView.MeasuredHeight);
			_contentView.View.Frame = _contentView.View.ComputeFrame(new Graphics.Rect(0, 0, dpWidth, dpHeight));
		}

		void OnFlyoutViewLayoutChanging()
		{
			// The second time this fires the non flyout part of the view
			// is visible to the user. I haven't found a better
			// mechanism to wire into in order to detect this
			if ((_initialLayoutChangeFired || FlyoutView.FlyoutBehavior == FlyoutBehavior.Locked) &&
				_flyoutContentView == null)
			{
				UpdateFlyoutContent();
			}

			_initialLayoutChangeFired = true;

			if (View?.MeasuredHeight > 0 &&
				View?.MeasuredWidth > 0 &&
				(_flyoutHeight != View.MeasuredHeight ||
				_flyoutWidth != View.MeasuredWidth)
			)
			{
				_flyoutHeight = View.MeasuredHeight;
				_flyoutWidth = View.MeasuredWidth;

				// Re-request insets so OnApplyWindowInsets re-evaluates whether
				// the bottom padding is still needed at the new flyout size.
				// Without this, the padding set during the first inset dispatch
				// (which may have been at full-screen height) would persist even
				// after FlyoutHeight is changed to a smaller value.
				ViewCompat.RequestApplyInsets(_rootView);

				// We wait to instantiate the flyout footer until we know the WxH of the flyout container
				if (_footerView == null)
					UpdateFlyoutFooter();

				UpdateFooterLayout();
				UpdateContentPadding();
			}
			else if (_contentView?.PlatformView is not null &&
				((_contentView.PlatformView.MeasuredHeight > 0 && _contentView.View.Frame.Width == 0) ||
				 (_contentView.PlatformView.MeasuredWidth > 0 && _contentView.View.Frame.Height == 0)))
			{
				SetContentViewFrame();
			}
		}

		public virtual void UpdateVerticalScrollMode()
		{
			if (_flyoutContentView is RecyclerView rv && rv.GetLayoutManager() is ScrollLayoutManager lm)
			{
				lm.ScrollVertically = _shellContext.Shell.FlyoutVerticalScrollMode;
			}
		}

		public virtual void UpdateFlyoutBackground()
		{
			if (_isContentDeferred)
				return;

			var brush = _shellContext.Shell.FlyoutBackground;
			if (Brush.IsNullOrEmpty(brush))
			{
				var color = _shellContext.Shell.FlyoutBackgroundColor;
				if (_defaultBackgroundColor is null)
				{
					if (RuntimeFeature.IsMaterial3Enabled)
					{
						var colorSurface = ContextExtensions.GetThemeAttrColor(_shellContext.AndroidContext, Resource.Attribute.colorSurface);
						_defaultBackgroundColor = new ColorDrawable(new AColor(colorSurface));
					}
					else
					{
						_defaultBackgroundColor = _rootView.Background;
					}
				}

				_rootView.Background = color == null ? _defaultBackgroundColor : new ColorDrawable(color.ToPlatform());
			}
			else
				_rootView.UpdateBackground(brush);

			UpdateFlyoutBgImageAsync();
		}

		void UpdateFlyoutBgImageAsync()
		{
			var imageSource = _shellContext.Shell.FlyoutBackgroundImage;

			if (imageSource == null || !_shellContext.Shell.IsSet(Shell.FlyoutBackgroundImageProperty))
			{
				if (_rootView.IndexOfChild(_bgImage) != -1)
					_rootView.RemoveView(_bgImage);
				return;
			}

			var services = MauiContext.Services;
			var provider = services.GetRequiredService<IImageSourceServiceProvider>();

			_bgImage.Clear();
			imageSource.LoadImage(MauiContext, result =>
			{
				_bgImage.SetImageDrawable(result?.Value);

				if (!_rootView.IsAlive())
					return;

				if (result?.Value == null)
				{
					if (_rootView.IndexOfChild(_bgImage) != -1)
						_rootView.RemoveView(_bgImage);

					return;
				}

				switch (_shellContext.Shell.FlyoutBackgroundImageAspect)
				{
					default:
					case Aspect.AspectFit:
						_bgImage.SetScaleType(ImageView.ScaleType.FitCenter);
						break;
					case Aspect.AspectFill:
						_bgImage.SetScaleType(ImageView.ScaleType.CenterCrop);
						break;
					case Aspect.Fill:
						_bgImage.SetScaleType(ImageView.ScaleType.FitXy);
						break;
				}

				if (_rootView.IndexOfChild(_bgImage) == -1)
				{
					if (_bgImage.SetElevation(float.MinValue))
						_rootView.AddView(_bgImage);
					else
						_rootView.AddView(_bgImage, 0);
				}
			});
		}

		public virtual void UpdateFlyoutHeaderBehavior()
		{
			if (_headerView == null)
				return;

			_headerView.SetFlyoutHeaderBehavior(_shellContext.Shell.FlyoutHeaderBehavior);

			switch (_shellContext.Shell.FlyoutHeaderBehavior)
			{
				case FlyoutHeaderBehavior.Default:
				case FlyoutHeaderBehavior.Fixed:
					_headerFrameLayout.LayoutParameters = new AppBarLayout.LayoutParams(LP.MatchParent, LP.WrapContent)
					{
						ScrollFlags = 0
					};
					break;
				case FlyoutHeaderBehavior.Scroll:
					_headerFrameLayout.LayoutParameters = new AppBarLayout.LayoutParams(LP.MatchParent, LP.WrapContent)
					{
						ScrollFlags = AppBarLayout.LayoutParams.ScrollFlagScroll
					};
					break;
				case FlyoutHeaderBehavior.CollapseOnScroll:
					_headerFrameLayout.LayoutParameters = new AppBarLayout.LayoutParams(LP.MatchParent, LP.WrapContent)
					{
						ScrollFlags = AppBarLayout.LayoutParams.ScrollFlagExitUntilCollapsed |
							AppBarLayout.LayoutParams.ScrollFlagScroll
					};
					break;
			}
		}

		int _lastAppbarLayoutOffset;
		public void OnOffsetChanged(AppBarLayout appBarLayout, int verticalOffset)
		{
			if (_lastAppbarLayoutOffset == verticalOffset)
				return;

			_lastAppbarLayoutOffset = verticalOffset;

			if (_headerView == null)
				return;

			var headerBehavior = _shellContext.Shell.FlyoutHeaderBehavior;
			if (headerBehavior != FlyoutHeaderBehavior.CollapseOnScroll)
			{
				_headerView.SetParentTopPadding(0);
				return;
			}

			_headerView.SetParentTopPadding(-verticalOffset);

		}

		internal void Disconnect()
		{
			UnsubscribeFromDrawerStateChanged();

			if (_rootView is CoordinatorLayout coordinator)
			{
				MauiWindowInsetListener.RemoveViewWithLocalListener(coordinator);
			}

			if (_shellContext?.Shell != null)
				_shellContext.Shell.PropertyChanged -= OnShellPropertyChanged;

			_flyoutHeader?.MeasureInvalidated -= OnFlyoutHeaderMeasureInvalidated;

			_flyoutHeader = null;

			_flyoutFooter = null;

			if (_footerView != null)
				_footerView.LayoutChange -= OnFooterViewLayoutChange;

			_footerView?.View = null;

			_headerView?.Disconnect();
			DisconnectRecyclerView();

			_contentView?.View = null;
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_disposed = true;

			if (disposing)
			{
				Disconnect();

				if (_appBar != null)
				{
					_appBar.RemoveOnOffsetChangedListener(this);

					if (_headerFrameLayout != null)
						_appBar.RemoveView(_headerFrameLayout);
				}

				if (_rootView != null && _footerView != null)
					_rootView.RemoveView(_footerView);

				if (View != null && View is ShellFlyoutLayout sfl)
				{
					sfl.LayoutChanging -= OnFlyoutViewLayoutChanging;
					sfl.LayoutChanging -= OnDeferredFlyoutLayout;
				}

				_headerView?.LayoutChange -= OnHeaderViewLayoutChange;

				_contentView?.View = null;

				_flyoutContentView?.Dispose();
				_headerView?.Dispose();

				_rootView?.Dispose();
				_defaultBackgroundColor?.Dispose();
				_bgImage?.Dispose();

				_contentView = null;
				_rootView = null;
				_headerView = null;
				_shellContext = null;
				_appBar = null;
				_flyoutContentView = null;
				_defaultBackgroundColor = null;
				_bgImage = null;
				_footerView = null;
			}

			base.Dispose(disposing);
		}

		// This view lets us use the top padding to "squish" the content down
		public class HeaderContainer : ContainerView
		{
			bool _isdisposed = false;
			private FlyoutHeaderBehavior _flyoutHeaderBehavior;

			public HeaderContainer(Context context, View view, IMauiContext mauiContext) : base(context, view, mauiContext)
			{
				Initialize(view);
			}

			void Initialize(View view)
			{
				view?.PropertyChanged += OnViewPropertyChanged;
			}

			void OnViewPropertyChanged(object sender, PropertyChangedEventArgs e)
			{
				if (e.PropertyName == PlatformConfiguration.AndroidSpecific.VisualElement.ElevationProperty.PropertyName)
				{
					UpdateElevation();
				}
			}

			void UpdateElevation()
			{
				if (Parent is AView view)
					ElevationHelper.SetElevation(view, View);
			}

			protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
			{
				UpdateMinimumHeight();

				base.OnMeasure(widthMeasureSpec, heightMeasureSpec);

				if (Parent is AView parentFrameLayout)
				{
					var headerOffsetFromParentContainer = (int)(DesiredSize.Height - MeasuredHeight);
					parentFrameLayout.SetPadding(0, headerOffsetFromParentContainer, 0, 0);

					// If the headerview has a minimum height set then we'll use
					// that for the minimum height on the header views frame layout parent
					// container
					// This is really only relevant with CollapseOnScroll where
					// the min height on the header view gets set to 56
					parentFrameLayout.SetMinimumHeight((int)MinimumSize.Height);
				}
			}

			protected override void OnLayout(bool changed, int l, int t, int r, int b)
			{
				UpdateElevation();

				base.OnLayout(changed, l, t, r, b);
			}

			protected override void Dispose(bool disposing)
			{
				if (_isdisposed)
					return;

				_isdisposed = true;

				if (disposing)
					Disconnect();

				base.Dispose(disposing);
			}

			internal void Disconnect()
			{
				View?.PropertyChanged -= OnViewPropertyChanged;
				View = null;
			}

			internal void SetFlyoutHeaderBehavior(FlyoutHeaderBehavior flyoutHeaderBehavior)
			{
				if (_flyoutHeaderBehavior == flyoutHeaderBehavior)
					return;

				_flyoutHeaderBehavior = flyoutHeaderBehavior;
				UpdateMinimumHeight();
			}

			void UpdateMinimumHeight()
			{
				var minHeight = 0;

				if (View?.MinimumHeightRequest > 0)
				{
					minHeight = (int)Context.ToPixels(View.MinimumHeightRequest);
				}
				else if (_flyoutHeaderBehavior == FlyoutHeaderBehavior.CollapseOnScroll)
				{
					minHeight = Context.GetActionBarHeight();
				}
				else
				{
					minHeight = 0;
				}

				if (MinimumHeight != minHeight)
					this.SetMinimumHeight(minHeight);

				if (Parent is AView frameLayoutView &&
					minHeight > frameLayoutView.MinimumHeight)
				{
					frameLayoutView.SetMinimumHeight(minHeight);
				}

				if (PlatformView is not null && PlatformView.MinimumHeight != minHeight)
				{
					PlatformView.SetMinimumHeight(minHeight);
				}
			}
		}
	}

	class RecyclerViewContainer : RecyclerView
	{
		bool _disposed;
		ScrollLayoutManager _layoutManager;

		public RecyclerViewContainer(Context context) : base(context)
		{
			SetClipToPadding(false);
			SetLayoutManager(_layoutManager = new ScrollLayoutManager(context, (int)Orientation.Vertical, false));
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_disposed = true;
			if (disposing)
			{
				SetLayoutManager(null);
				var adapter = this.GetAdapter();
				SetAdapter(null);
				adapter?.Dispose();
				_layoutManager?.Dispose();
				_layoutManager = null;
			}

			base.Dispose(disposing);
		}
	}

	internal sealed class ScrollLayoutManager : LinearLayoutManager
	{
		public ScrollMode ScrollVertically { get; set; } = ScrollMode.Auto;

		public ScrollLayoutManager(Context context, int orientation, bool reverseLayout) : base(context, orientation, reverseLayout)
		{
		}

		int GetVisibleChildCount()
		{
			var firstVisibleIndex = FindFirstCompletelyVisibleItemPosition();
			var lastVisibleIndex = FindLastCompletelyVisibleItemPosition();
			return lastVisibleIndex - firstVisibleIndex + 1;
		}

		public override bool CanScrollVertically()
		{
			switch (ScrollVertically)
			{
				case ScrollMode.Disabled:
					return false;
				case ScrollMode.Enabled:
					return true;
				default:
				case ScrollMode.Auto:
					return ChildCount > GetVisibleChildCount();
			}
		}
	}
}