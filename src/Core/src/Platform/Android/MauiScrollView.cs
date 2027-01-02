using System;
using Android.Animation;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Hardware.Lights;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using AndroidX.Core.Widget;
using ALayoutDirection = Android.Views.LayoutDirection;
using SystemClock = Android.OS.SystemClock;

namespace Microsoft.Maui.Platform
{
	public class MauiScrollView : NestedScrollView, IScrollBarView, NestedScrollView.IOnScrollChangeListener, ICrossPlatformLayoutBacking, IHandleWindowInsets, IVisualTreeElementProvidable, IReportsFocusChanges
	{
		View? _content;
		ContentViewGroup? _insetPanel;
		readonly Context _context;
		MauiHorizontalScrollView? _hScrollView;
		bool _isBidirectional;
		ScrollOrientation _scrollOrientation = ScrollOrientation.Vertical;
		ScrollBarVisibility _defaultHorizontalScrollVisibility;
		ScrollBarVisibility _defaultVerticalScrollVisibility;
		ScrollBarVisibility _horizontalScrollVisibility;
		bool _didSafeAreaEdgeConfigurationChange = true;
		bool _isInsetListenerSet;
		bool _isTouchScrolling;
		bool _isFlinging;
		long _gcInteraction;
		Java.Lang.IRunnable? _setAppBarLiftTargetRunnable;
		ALayoutDirection _prevLayoutDirection = ALayoutDirection.Ltr;
		bool _checkedForRtlScroll;

		internal float LastX { get; set; }
		internal float LastY { get; set; }

		internal bool ShouldSkipOnTouch;
		internal int HorizontalScrollOffset => _hScrollView?.ScrollX ?? 0;

		// Stores the parent touch listener so horizontal ScrollView taps can be forwarded to it directly.
		internal IOnTouchListener? _touchListener;

		public override void SetOnTouchListener(IOnTouchListener? touchListener)
		{
			_touchListener = touchListener;
			base.SetOnTouchListener(touchListener);
		}

		public MauiScrollView(Context context) : base(context)
		{
			_context = context;
		}

		public MauiScrollView(Context context, IAttributeSet attrs) : base(context, attrs)
		{
			_context = context;
		}

		public MauiScrollView(Context context, IAttributeSet attrs, int defStyleAttr) : base(context, attrs, defStyleAttr)
		{
			_context = context;
		}

		protected override void OnFocusChanged(bool gainFocus, FocusSearchDirection direction, global::Android.Graphics.Rect? previouslyFocusedRect)
		{
			var notifyAfterNative = PlatformFocusTracker.OnFocusChangedBeforeNativeCallbacks(this, gainFocus);
			base.OnFocusChanged(gainFocus, direction, previouslyFocusedRect);
			if (notifyAfterNative)
				PlatformFocusTracker.OnFocusChangedAfterNativeCallbacks(this, gainFocus);
		}

		protected MauiScrollView(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
		{
			var context = Context;
			ArgumentNullException.ThrowIfNull(context);
			_context = context;
		}
		public ICrossPlatformLayout? CrossPlatformLayout
		{
			get; set;
		}

		IVisualTreeElement? IVisualTreeElementProvidable.GetElement() => CrossPlatformLayout as IVisualTreeElement;

		public override void OnAttachedToWindow()
		{
			base.OnAttachedToWindow();
			_isInsetListenerSet = MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(this, _context);

			if (RuntimeFeature.IsMaterial3Enabled)
			{
				// Pin the MAUI navigation AppBarLayout's lift-on-scroll target to this NestedScrollView.
				// Otherwise AppBarLayout auto-detects the outer FragmentContainerView as the scrolling target,
				// and its ViewTreeObserver-driven shouldLift() check evaluates canScrollVertically() on the
				// container (which is always 0), causing the lifted state to flip on every layout pass
				// triggered by sibling views (e.g. CheckBox/Switch state animations) and producing a
				// visible scrolledContainerColor flicker.
				// Use Post() to defer until layout is complete — when this ScrollView is inside
				// a CarouselView, adjacent off-screen pages also attach and we need to verify
				// the view is actually on-screen before claiming the lift target.
				PostTrySetAppBarLiftTargetIfOnScreen();
			}
		}

		protected override void OnDetachedFromWindow()
		{
			// Clean up AppBar listener while the ViewTreeObserver is still valid.
			if (RuntimeFeature.IsMaterial3Enabled)
			{
				ClearAppBarLiftTargetAndPendingPost();
			}

			_isTouchScrolling = false;
			_isFlinging = false;
			InteractionGCRegion.EndInteraction(ref _gcInteraction);

			base.OnDetachedFromWindow();
			if (_isInsetListenerSet)
				MauiWindowInsetListenerExtensions.RemoveMauiWindowInsetListener(this, _context);

			_isInsetListenerSet = false;
			_didSafeAreaEdgeConfigurationChange = true;
		}

		protected override void OnVisibilityChanged(View changedView, ViewStates visibility)
		{
			base.OnVisibilityChanged(changedView, visibility);

			if (changedView != this)
			{
				return;
			}

			if (!RuntimeFeature.IsMaterial3Enabled)
			{
				return;
			}

			if (visibility == ViewStates.Visible)
			{
				PostTrySetAppBarLiftTargetIfOnScreen();
			}
			else
			{
				ClearAppBarLiftTargetAndPendingPost();
			}
		}

		void PostTrySetAppBarLiftTargetIfOnScreen()
		{
			var runnable = GetOrCreateSetAppBarLiftTargetRunnable();
			RemoveCallbacks(runnable);
			Post(runnable);
		}

		void ClearAppBarLiftTargetAndPendingPost()
		{
			if (_setAppBarLiftTargetRunnable is not null)
			{
				RemoveCallbacks(_setAppBarLiftTargetRunnable);
			}

			this.ClearAppBarLiftTarget();
		}

		Java.Lang.IRunnable GetOrCreateSetAppBarLiftTargetRunnable()
		{
			return _setAppBarLiftTargetRunnable ??= new Java.Lang.Runnable(() => this.TrySetAppBarLiftTargetIfOnScreen());
		}

		#region IHandleWindowInsets Implementation

		(int left, int top, int right, int bottom) _originalPadding;
		bool _hasStoredOriginalPadding;


		WindowInsetsCompat? IHandleWindowInsets.HandleWindowInsets(View view, WindowInsetsCompat insets)
		{
			// If we don't have a cross platform layout or insets are null just return
			if (CrossPlatformLayout is null || insets is null)
			{
				return insets;
			}

			if (!_hasStoredOriginalPadding)
			{
				_originalPadding = (PaddingLeft, PaddingTop, PaddingRight, PaddingBottom);
				_hasStoredOriginalPadding = true;
			}

			return SafeAreaExtensions.ApplyAdjustedSafeAreaInsetsPx(insets, CrossPlatformLayout, _context, view);

		}

		void IHandleWindowInsets.ResetWindowInsets(View view)
		{
			if (_hasStoredOriginalPadding)
			{
				SetPadding(_originalPadding.left, _originalPadding.top, _originalPadding.right, _originalPadding.bottom);
			}
		}

		#endregion

		public void SetHorizontalScrollBarVisibility(ScrollBarVisibility scrollBarVisibility)
		{
			_horizontalScrollVisibility = scrollBarVisibility;
			if (_hScrollView == null)
			{
				return;
			}

			if (_defaultHorizontalScrollVisibility == 0)
			{
				_defaultHorizontalScrollVisibility = _hScrollView.HorizontalScrollBarEnabled ? ScrollBarVisibility.Always : ScrollBarVisibility.Never;
			}

			if (scrollBarVisibility == ScrollBarVisibility.Default)
			{
				scrollBarVisibility = _defaultHorizontalScrollVisibility;
			}

			_hScrollView.HorizontalScrollBarEnabled = scrollBarVisibility == ScrollBarVisibility.Always;
			_hScrollView.ScrollbarFadingEnabled = _horizontalScrollVisibility != ScrollBarVisibility.Always;
			PlatformInterop.RequestLayoutIfNeeded(_hScrollView);
		}

		public void SetVerticalScrollBarVisibility(ScrollBarVisibility scrollBarVisibility)
		{
			ScrollBarVisibility verticalScrollVisibility = scrollBarVisibility;

			if (_defaultVerticalScrollVisibility == 0)
				_defaultVerticalScrollVisibility = VerticalScrollBarEnabled ? ScrollBarVisibility.Always : ScrollBarVisibility.Never;

			if (scrollBarVisibility == ScrollBarVisibility.Default)
				scrollBarVisibility = _defaultVerticalScrollVisibility;

			VerticalScrollBarEnabled = scrollBarVisibility == ScrollBarVisibility.Always;
			ScrollbarFadingEnabled = verticalScrollVisibility != ScrollBarVisibility.Always;
			PlatformInterop.RequestLayoutIfNeeded(this);
		}

		public void SetContent(View content)
		{
			_content = content;
			SetOrientation(_scrollOrientation);
		}

		/// <summary>
		/// The panel that ScrollViewHandler inserts between this view and the cross-platform content
		/// to apply the content's padding and margin, while it is attached to this view (directly, or
		/// through the horizontal scroll view).
		/// </summary>
		internal ContentViewGroup? InsetPanel
		{
			get
			{
				// The panel can be detached by the public content APIs (RemoveAllViews, SetContent),
				// so check where it is now, as the tag lookup this replaces did.
				if (_insetPanel?.Parent is not { } parent)
					return null;

				if (ReferenceEquals(parent, this))
					return _insetPanel;

				if (ReferenceEquals(parent, _hScrollView) && ReferenceEquals(_hScrollView?.Parent, this))
					return _insetPanel;

				return null;
			}
		}

		internal void SetInsetPanel(ContentViewGroup insetPanel)
		{
			SetContent(insetPanel);
			_insetPanel = insetPanel;
		}

		public void SetOrientation(ScrollOrientation orientation)
		{
			bool orientationChanged = _scrollOrientation != orientation;
			_scrollOrientation = orientation;

			// Reset RTL tracking when orientation changes
			if (orientationChanged)
			{
				_checkedForRtlScroll = false;
			}

			if (orientation == ScrollOrientation.Horizontal || orientation == ScrollOrientation.Both)
			{
				if (_hScrollView == null)
				{
					_hScrollView = new MauiHorizontalScrollView(Context, this)
					{
						FillViewport = true
					};

					_hScrollView.HorizontalFadingEdgeEnabled = HorizontalFadingEdgeEnabled;
					_hScrollView.SetFadingEdgeLength(HorizontalFadingEdgeLength);
					SetHorizontalScrollBarVisibility(_horizontalScrollVisibility);
				}

				_hScrollView.IsBidirectional = _isBidirectional = orientation == ScrollOrientation.Both;

				if (_hScrollView.Parent != this)
				{
					if (_content != null)
					{
						_content.RemoveFromParent();
						_hScrollView.AddView(_content);
					}

					AddView(_hScrollView);
				}
				// If the user has changed between horiztonal and both we want to request a new layout
				// so the Horizontal Layout can be adjusted to satisfy the new orientation.
				else if (orientationChanged)
				{
					PlatformInterop.RequestLayoutIfNeeded(this);
				}
			}
			else
			{
				if (_content != null && _content.Parent != this)
				{
					_content.RemoveFromParent();
					_hScrollView?.RemoveFromParent();
					AddView(_content);
				}
			}
		}

		internal void UpdateFlowDirection(IView view)
		{
			var layoutDirection = ViewExtensions.GetLayoutDirection(view);

			// Handle FlowDirection specifically for horizontal scroll view
			if (_hScrollView != null && _scrollOrientation == ScrollOrientation.Horizontal)
			{
				if (_prevLayoutDirection != layoutDirection)
				{
					_prevLayoutDirection = layoutDirection;
					_hScrollView.LayoutDirection = layoutDirection;
					_checkedForRtlScroll = false; // Reset to allow re-evaluation
				}
			}
			else
			{
				// Fallback to default mechanism for other cases (vertical scroll or no horizontal scroll)
				// Use the common ViewExtensions logic for standard FlowDirection handling
				this.LayoutDirection = layoutDirection;
			}
		}

		public override bool OnInterceptTouchEvent(MotionEvent? ev)
		{
			// See also MauiHorizontalScrollView notes in OnInterceptTouchEvent

			if (ev == null)
				return false;

			// set the start point for the bidirectional scroll; 
			// Down is swallowed by other controls, so we'll just sneak this in here without actually preventing
			// other controls from getting the event.			
			if (_isBidirectional && ev.Action == MotionEventActions.Down)
			{
				LastY = ev.RawY;
				LastX = ev.RawX;
			}

			return base.OnInterceptTouchEvent(ev);
		}

		public override bool OnTouchEvent(MotionEvent? ev)
		{
			if (ev == null || !Enabled || _scrollOrientation == ScrollOrientation.Neither)
				return false;

			if (ShouldSkipOnTouch)
			{
				ShouldSkipOnTouch = false;
				return false;
			}


			// The nested ScrollViews will allow us to scroll EITHER vertically OR horizontally in a single gesture.
			// This will allow us to also scroll diagonally.
			// We'll fall through to the base event so we still get the fling from the ScrollViews.
			// We have to do this in both ScrollViews, since a single gesture will be owned by one or the other, depending
			// on the initial direction of movement (i.e., horizontal/vertical).
			if (_isBidirectional) // // See also MauiHorizontalScrollView notes in OnInterceptTouchEvent
			{
				float dX = LastX - ev.RawX;

				LastY = ev.RawY;
				LastX = ev.RawX;
				if (ev.Action == MotionEventActions.Move)
				{
					foreach (MauiHorizontalScrollView child in this.GetChildrenOfType<MauiHorizontalScrollView>())
					{
						child.ScrollBy((int)dX, 0);
						break;
					}
					// Fall through to base.OnTouchEvent, it'll take care of the Y scrolling				
				}
			}

			return base.OnTouchEvent(ev);
		}

		// NestedScrollView starts and stops a touch-type nested scroll for each touch sequence and a
		// non-touch one for each fling, so together they span the whole interaction.
		public override bool StartNestedScroll(ScrollAxis axes, int type)
		{
			var result = base.StartNestedScroll(axes, type);
			SetNestedScrolling(type, true);
			return result;
		}

		public override void StopNestedScroll(int type)
		{
			base.StopNestedScroll(type);
			SetNestedScrolling(type, false);
		}

		void SetNestedScrolling(int type, bool scrolling)
		{
			if (type == ViewCompat.TypeTouch)
				_isTouchScrolling = scrolling;
			else
				_isFlinging = scrolling;

			if (_isTouchScrolling || _isFlinging)
			{
				if (_gcInteraction == 0)
					_gcInteraction = InteractionGCRegion.BeginInteraction();
			}
			else
			{
				InteractionGCRegion.EndInteraction(ref _gcInteraction);
			}
		}

		void IScrollBarView.AwakenScrollBars()
		{
			base.AwakenScrollBars();
		}

		bool IScrollBarView.ScrollBarsInitialized { get; set; }

		protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
		{
			base.OnMeasure(widthMeasureSpec, heightMeasureSpec);

			// If we have bidirectional scrolling then we can just let everything flow through naturally.
			// The HorizontalScrollView will automatically size its height to the content and thus enable
			// vertical scolling
			// If we're only enabling horizontal scrolling then we want to force the horizontal scrollView
			// to be the same size as the NestedScrollView this way it can't be scrolled vertically
			if (_hScrollView?.Parent == this && _content is not null && !_isBidirectional)
			{
				// Subtract padding (e.g. from SafeArea insets) so the child fits the content area exactly;
				// otherwise NestedScrollView sees the overflow as vertical scroll range.
				var hScrollViewHeight = Math.Max(0, this.MeasuredHeight - PaddingTop - PaddingBottom);
				var hScrollViewWidth = Math.Max(0, this.MeasuredWidth - PaddingLeft - PaddingRight);

				_hScrollView.Measure(MeasureSpec.MakeMeasureSpec(hScrollViewWidth, MeasureSpecMode.Exactly),
					MeasureSpec.MakeMeasureSpec(hScrollViewHeight, MeasureSpecMode.Exactly));
			}
		}

		protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
		{
			base.OnLayout(changed, left, top, right, bottom);

			if (_hScrollView?.Parent == this && _content is not null)
			{
				var scrollViewContentHeight = _content.Height;
				var hScrollViewHeight = Math.Max(0, (bottom - top) - PaddingTop - PaddingBottom);
				var hScrollViewWidth = Math.Max(0, (right - left) - PaddingLeft - PaddingRight);

				//if we are scrolling both ways we need to lay out our MauiHorizontalScrollView with more than the available height
				//so its parent the NestedScrollView can scroll vertically
				hScrollViewHeight = _isBidirectional ? Math.Max(hScrollViewHeight, scrollViewContentHeight) : hScrollViewHeight;
				_hScrollView.Layout(PaddingLeft, PaddingTop, PaddingLeft + hScrollViewWidth, PaddingTop + hScrollViewHeight);
			}

			// Handle RTL initial positioning
			if (!_checkedForRtlScroll && _hScrollView != null && _scrollOrientation == ScrollOrientation.Horizontal)
			{
				if (_hScrollView.LayoutDirection == ALayoutDirection.Rtl)
				{
					Post(() =>
					{
						// Scroll to the right end for RTL
						_hScrollView?.ScrollTo(_hScrollView?.GetChildAt(0)?.Width ?? 0, 0);
					});
				}
			}

			_checkedForRtlScroll = true;

			if (_isInsetListenerSet &&
				(_didSafeAreaEdgeConfigurationChange ||
					(changed && SafeAreaExtensions.ShouldReapplyInsetsForResize(CrossPlatformLayout, this))))
			{
				ViewCompat.RequestApplyInsets(this);
				_didSafeAreaEdgeConfigurationChange = false;
			}
		}

		protected override void OnConfigurationChanged(Configuration? newConfig)
		{
			base.OnConfigurationChanged(newConfig);

			MauiWindowInsetListener.FindListenerForView(this)?.ResetView(this);
			_didSafeAreaEdgeConfigurationChange = true;
		}

		/// <summary>
		/// Marks that the SafeAreaEdges configuration changed so we re-request window insets next layout.
		/// </summary>
		internal void MarkSafeAreaEdgeConfigurationChanged()
		{
			_isInsetListenerSet = MauiWindowInsetListenerExtensions.RefreshMauiWindowInsetListener(this, _context);
			_didSafeAreaEdgeConfigurationChange = true;
			RequestLayout();
		}

		public void ScrollTo(int x, int y, bool instant, Action finished)
		{
			if (instant)
			{
				JumpTo(x, y, finished);
			}
			else
			{
				SmoothScrollTo(x, y, finished);
			}
		}

		void JumpTo(int x, int y, Action finished)
		{
			switch (_scrollOrientation)
			{
				case ScrollOrientation.Vertical:
					ScrollTo(x, y);
					break;
				case ScrollOrientation.Horizontal:
					_hScrollView?.ScrollTo(x, y);
					break;
				case ScrollOrientation.Both:
					_hScrollView?.ScrollTo(x, y);
					ScrollTo(x, y);
					break;
				case ScrollOrientation.Neither:
					break;
			}

			finished();
		}

		static int GetDistance(double start, double position, double v)
		{
			return (int)(start + (position - start) * v);
		}

		void SmoothScrollTo(int x, int y, Action finished)
		{
			int currentX = _scrollOrientation == ScrollOrientation.Horizontal || _scrollOrientation == ScrollOrientation.Both ? _hScrollView!.ScrollX : ScrollX;
			int currentY = _scrollOrientation == ScrollOrientation.Vertical || _scrollOrientation == ScrollOrientation.Both ? ScrollY : _hScrollView!.ScrollY;

			new SmoothScrollAnimation(this, currentX, currentY, x, y, finished).Start();
		}

		void SmoothScrollStep(int startX, int startY, int x, int y, double fraction)
		{
			int distX = GetDistance(startX, x, fraction);
			int distY = GetDistance(startY, y, fraction);

			switch (_scrollOrientation)
			{
				case ScrollOrientation.Horizontal:
					_hScrollView?.ScrollTo(distX, distY);
					break;
				case ScrollOrientation.Vertical:
					ScrollTo(distX, distY);
					break;
				default:
					_hScrollView?.ScrollTo(distX, distY);
					ScrollTo(distX, distY);
					break;
			}
		}

		// One listener for both the frame updates and the end of a smooth scroll. The update and end events
		// would each create their own Java listener, and reading ValueAnimator.AnimatedValue would create a
		// java.lang.Float peer on every frame; AnimatedFraction is a primitive (the same value, as the
		// animator runs from 0 to 1). Overlapping scrolls keep their own animations and callbacks, as before.
		sealed class SmoothScrollAnimation : Java.Lang.Object, ValueAnimator.IAnimatorUpdateListener, Animator.IAnimatorListener
		{
			readonly MauiScrollView _scrollView;
			readonly ValueAnimator _animator;
			readonly int _startX, _startY, _x, _y;
			Action? _finished;

			public SmoothScrollAnimation(MauiScrollView scrollView, int startX, int startY, int x, int y, Action finished)
			{
				_scrollView = scrollView;
				_startX = startX;
				_startY = startY;
				_x = x;
				_y = y;
				_finished = finished;

				_animator = ValueAnimator.OfFloat(0f, 1f)!;
				_animator.SetDuration(1000);
				_animator.AddUpdateListener(this);
				_animator.AddListener(this);
			}

			public void Start() => _animator.Start();

			public void OnAnimationUpdate(ValueAnimator animation) =>
				_scrollView.SmoothScrollStep(_startX, _startY, _x, _y, animation.AnimatedFraction);

			public void OnAnimationEnd(Animator animation)
			{
				var finished = _finished;
				if (finished is null)
					return;

				_finished = null;

				// The animator calls nothing after the end, so its peers can go now rather than after the next GCs.
				_animator.RemoveAllUpdateListeners();
				_animator.RemoveAllListeners();
				_animator.Dispose();
				Dispose();

				finished();
			}

			public void OnAnimationCancel(Animator animation)
			{
			}

			public void OnAnimationRepeat(Animator animation)
			{
			}

			public void OnAnimationStart(Animator animation)
			{
			}
		}

#pragma warning disable CA1822 // DO NOT REMOVE! Needed because dotnet format will else try to make this static and break things
		void IOnScrollChangeListener.OnScrollChange(NestedScrollView? v, int scrollX, int scrollY, int oldScrollX, int oldScrollY)
#pragma warning restore CA1822
		{
			_checkedForRtlScroll = true;
			OnScrollChanged(scrollX, scrollY, oldScrollX, oldScrollY);
		}
	}

	public class MauiHorizontalScrollView : HorizontalScrollView, IScrollBarView
	{
		const long SettleTimeMs = 50;

		readonly MauiScrollView? _parentScrollView;
		bool _isTouchDown;
		long _gcInteraction;
		int _settleScrollX;
		long _settleSinceMs;
		Java.Lang.Runnable? _settleCheck;

		protected MauiHorizontalScrollView(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
		{
		}

		public MauiHorizontalScrollView(Context? context, MauiScrollView parentScrollView) : base(context)
		{
			_parentScrollView = parentScrollView;
			Tag = "Microsoft.Maui.Android.HorizontalScrollView";
		}

		public MauiHorizontalScrollView(Context? context, IAttributeSet? attrs) : base(context, attrs)
		{
		}

		public MauiHorizontalScrollView(Context? context, IAttributeSet? attrs, int defStyleAttr) : base(context, attrs, defStyleAttr)
		{
		}

		public MauiHorizontalScrollView(Context? context, IAttributeSet? attrs, int defStyleAttr, int defStyleRes) : base(context, attrs, defStyleAttr, defStyleRes)
		{
		}

		internal bool IsBidirectional { get; set; }

		public override void Draw(Canvas? canvas)
		{
			try
			{
				if (canvas is not null)
					PlatformInterop.ClipToCurrentBounds(canvas);

				base.Draw(canvas!);
			}
			catch (Java.Lang.NullPointerException)
			{
				// This will most likely never run since UpdateScrollBars is called 
				// when the scrollbars visibilities are updated but I left it here
				// just in case there's an edge case that causes an exception
				this.HandleScrollBarVisibilityChange();
			}
		}

		public override bool OnInterceptTouchEvent(MotionEvent? ev)
		{
			if (ev == null || _parentScrollView == null)
				return false;

			// TODO ezhart 2021-07-12 The previous version of this checked _renderer.Element.InputTransparent; we don't have acces to that here,
			// and I'm not sure it even applies. We need to determine whether touch events will get here at all if we've marked the ScrollView InputTransparent
			// We _should_ be able to deal with it at the handler level by force-setting an OnTouchListener for the PlatformView that always returns false; then we
			// can just stop worrying about it here because the touches _can't_ reach this.

			// set the start point for the bidirectional scroll; 
			// Down is swallowed by other controls, so we'll just sneak this in here without actually preventing
			// other controls from getting the event.
			if (IsBidirectional && ev.Action == MotionEventActions.Down)
			{
				_parentScrollView.LastY = ev.RawY;
				_parentScrollView.LastX = ev.RawX;
			}

			return base.OnInterceptTouchEvent(ev);
		}

		public override bool OnTouchEvent(MotionEvent? ev)
		{
			if (ev == null || _parentScrollView == null)
				return false;

			if (!_parentScrollView.Enabled)
				return false;

			// OnTouchEvent is only called when no child has claimed the touch event, which mirrors
			// exactly when a vertical ScrollView's touch listener fires. We invoke the parent's
			// stored touch listener here so TapGestureRecognizers on a horizontal/both ScrollView
			// fire correctly.
			_parentScrollView._touchListener?.OnTouch(_parentScrollView, ev);

			// If the touch is caught by the horizontal scrollview, forward it to the parent 
			_parentScrollView.ShouldSkipOnTouch = true;
			_parentScrollView.OnTouchEvent(ev);

			// The nested ScrollViews will allow us to scroll EITHER vertically OR horizontally in a single gesture.
			// This will allow us to also scroll diagonally.
			// We'll fall through to the base event so we still get the fling from the ScrollViews.
			// We have to do this in both ScrollViews, since a single gesture will be owned by one or the other, depending
			// on the initial direction of movement (i.e., horizontal/vertical).
			if (IsBidirectional)
			{
				float dY = _parentScrollView.LastY - ev.RawY;

				_parentScrollView.LastY = ev.RawY;
				_parentScrollView.LastX = ev.RawX;
				if (ev.Action == MotionEventActions.Move)
				{
					_parentScrollView.ScrollBy(0, (int)dY);
					// Fall through to base.OnTouchEvent, it'll take care of the X scrolling 					
				}
			}

			return base.OnTouchEvent(ev);
		}

		public override bool HorizontalScrollBarEnabled
		{
			get { return base.HorizontalScrollBarEnabled; }
			set
			{
				base.HorizontalScrollBarEnabled = value;
			}
		}

		void IScrollBarView.AwakenScrollBars()
		{
			base.AwakenScrollBars();
		}

		bool IScrollBarView.ScrollBarsInitialized { get; set; }

		public override bool DispatchTouchEvent(MotionEvent? ev)
		{
			var action = ev?.ActionMasked;
			if (action == MotionEventActions.Down)
			{
				_isTouchDown = true;
			}

			var handled = base.DispatchTouchEvent(ev);

			if (action is MotionEventActions.Up or MotionEventActions.Cancel)
			{
				_isTouchDown = false;
				if (_gcInteraction != 0)
					StartSettleCheck();
			}

			return handled;
		}

		protected override void OnDetachedFromWindow()
		{
			EndGCInteraction();
			base.OnDetachedFromWindow();
		}

		// HorizontalScrollView reports neither the start of a drag nor the end of a fling, so a
		// user scroll starts when the position changes under a finger and ends once the position
		// has stopped changing after the finger lifts.
		void StartSettleCheck()
		{
			_settleScrollX = ScrollX;
			_settleSinceMs = SystemClock.UptimeMillis();
			_settleCheck ??= new Java.Lang.Runnable(CheckSettled);
			RemoveCallbacks(_settleCheck);
			PostOnAnimation(_settleCheck);
		}

		void CheckSettled()
		{
			if (_gcInteraction == 0 || _isTouchDown)
				return;

			var now = SystemClock.UptimeMillis();
			if (ScrollX != _settleScrollX)
			{
				_settleScrollX = ScrollX;
				_settleSinceMs = now;
			}
			// The end of a fling moves by a pixel only every few frames, so wait until the position
			// has been still for a while.
			else if (now - _settleSinceMs >= SettleTimeMs)
			{
				InteractionGCRegion.EndInteraction(ref _gcInteraction);
				return;
			}

			PostOnAnimation(_settleCheck);
		}

		void EndGCInteraction()
		{
			_isTouchDown = false;
			if (_settleCheck is not null)
			{
				RemoveCallbacks(_settleCheck);
				_settleCheck.Dispose();
				_settleCheck = null;
			}
			InteractionGCRegion.EndInteraction(ref _gcInteraction);
		}

		protected override void OnScrollChanged(int l, int t, int oldl, int oldt)
		{
			base.OnScrollChanged(l, t, oldl, oldt);

			if (_isTouchDown && _gcInteraction == 0)
				_gcInteraction = InteractionGCRegion.BeginInteraction();

			if (_parentScrollView is NestedScrollView.IOnScrollChangeListener scrollChangeListener)
			{
				scrollChangeListener.OnScrollChange(_parentScrollView, l, t, oldl, oldt);
			}
		}
	}

	internal interface IScrollBarView
	{
		bool ScrollBarsInitialized { get; set; }
		bool ScrollbarFadingEnabled { get; set; }
		void AwakenScrollBars();
	}
}
