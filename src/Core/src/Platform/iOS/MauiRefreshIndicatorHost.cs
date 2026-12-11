using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Hosts a custom pull-to-refresh indicator inside the <see cref="UIRefreshControl"/> of a <see cref="MauiRefreshView"/>.
	/// </summary>
	/// <remarks>
	/// Only created when a custom indicator is requested. UIRefreshControl keeps driving the gesture, thresholds,
	/// content insets and animations; its own content is hidden and this host follows the control's frame.
	/// </remarks>
	internal sealed class MauiRefreshIndicatorHost : UIView, IPlatformMeasureInvalidationController
	{
		WeakReference<UIRefreshControl> _refreshControl;
		readonly List<UIView> _hiddenViews = new();
		WeakReference<IView>? _indicator;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Callers pass a callback that only holds a weak reference to the virtual view.")]
		Action<double, bool, bool>? _onChanged;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The KVO callback only holds a weak reference to this host and is disposed on Detach.")]
		IDisposable? _offsetObserver;
		WeakReference<UIScrollView>? _observedScrollView;
		CGSize _indicatorSize;
		nfloat _measuredWidth = -1;
		double _lastProgress = double.NaN;
		bool _lastRefreshing;
		bool _lastActive;
		bool _settling;
		bool _wasRefreshing;
		bool _settleTouchActive;
		DateTime? _settleRestSince;
		DateTime _settleStart;
		bool _isAttached;

		public MauiRefreshIndicatorHost(UIRefreshControl refreshControl)
		{
			_refreshControl = new WeakReference<UIRefreshControl>(refreshControl);
			UserInteractionEnabled = false;
			AccessibilityElementsHidden = true;
			IsAccessibilityElement = false;
			ClipsToBounds = false;
			BackgroundColor = UIColor.Clear;
		}

		internal IView? Indicator => _indicator is not null && _indicator.TryGetTarget(out var indicator) ? indicator : null;

		internal UIView? IndicatorPlatformView => Indicator?.Handler?.PlatformView as UIView;

		UIRefreshControl? RefreshControl => _refreshControl.TryGetTarget(out var control) ? control : null;

		internal void Attach(IView indicator, IMauiContext mauiContext, Action<double, bool, bool> onChanged)
		{
			_onChanged = onChanged;
			_isAttached = true;
			// Report the current state to the new callback even if it hasn't changed natively.
			_lastProgress = double.NaN;

			if (!ReferenceEquals(Indicator, indicator))
			{
				IndicatorPlatformView?.RemoveFromSuperview();
				_indicator = new WeakReference<IView>(indicator);
				_measuredWidth = -1;
				var platformView = indicator.ToPlatform(mauiContext);
				// Creating the platform view runs template code, which can detach or replace this indicator.
				if (!ReferenceEquals(Indicator, indicator))
					return;
				platformView.RemoveFromSuperview();
				AddSubview(platformView);
			}

			if (RefreshControl is UIRefreshControl control && !ReferenceEquals(Superview, control))
				control.AddSubview(this);

			ScrollViewChanged();
			Sync();
		}

		internal void Detach()
		{
			// Cleared first: removing this view triggers MovedToWindow, which must not observe again.
			_isAttached = false;
			StopObserving();
			RestoreNativeContent();
			IndicatorPlatformView?.RemoveFromSuperview();
			RemoveFromSuperview();
			_indicator = null;
			_onChanged = null;
			ResetSettling();
		}

		/// <summary>Moves this host to a control that replaced the one it was created for.</summary>
		internal void SetRefreshControl(UIRefreshControl refreshControl)
		{
			StopObserving();
			RestoreNativeContent();
			RemoveFromSuperview();
			_refreshControl = new WeakReference<UIRefreshControl>(refreshControl);
			_lastProgress = double.NaN;
			ResetSettling();

			if (_isAttached)
				refreshControl.AddSubview(this);
		}

		internal void InvalidateIndicatorMeasure()
		{
			_measuredWidth = -1;
			Sync();
		}

		// The indicator's size never affects the refresh control or the scroll view, so stop invalidations here
		// rather than re-laying out the whole scroll content whenever the indicator changes during a pull.
		bool IPlatformMeasureInvalidationController.InvalidateMeasure(bool isPropagating)
		{
			_measuredWidth = -1;
			SetNeedsLayout();
			return false;
		}

		void IPlatformMeasureInvalidationController.InvalidateAncestorsMeasuresWhenMovedToWindow() =>
			_measuredWidth = -1;

		/// <summary>Re-targets the content offset observer when the refresh control moves to another scroll view or window.</summary>
		internal void ScrollViewChanged()
		{
			// The observer references the scroll view, which retains this host through the refresh control,
			// so only observe while on screen.
			var scrollView = _isAttached && Window is not null ? RefreshControl?.Superview as UIScrollView : null;
			UIScrollView? observed = null;
			_observedScrollView?.TryGetTarget(out observed);

			if (ReferenceEquals(scrollView, observed))
				return;

			StopObserving();

			if (scrollView is not null)
			{
				_observedScrollView = new WeakReference<UIScrollView>(scrollView);
				var weakHost = new WeakReference<MauiRefreshIndicatorHost>(this);
				_offsetObserver = scrollView.AddObserver("contentOffset", NSKeyValueObservingOptions.New, _ =>
				{
					if (weakHost.TryGetTarget(out var host))
						host.Sync();
				});
			}
		}

		void StopObserving()
		{
			_offsetObserver?.Dispose();
			_offsetObserver = null;
			_observedScrollView = null;
		}

		public override void MovedToWindow()
		{
			base.MovedToWindow();
			ScrollViewChanged();
			Sync();
		}

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();

			// Reached when the indicator invalidates its measure, so measure it again.
			_measuredWidth = -1;
			Sync();
		}

		void HideNativeContent()
		{
			if (RefreshControl is not UIRefreshControl control)
				return;

			foreach (var subview in control.Subviews)
			{
				if (ReferenceEquals(subview, this) || subview.Hidden)
					continue;

				subview.Hidden = true;
				_hiddenViews.Add(subview);
			}
		}

		void RestoreNativeContent()
		{
			foreach (var view in _hiddenViews)
				view.Hidden = false;
			_hiddenViews.Clear();
		}

		internal void Sync()
		{
			if (Indicator is not IView indicator || RefreshControl is not UIRefreshControl control || !ReferenceEquals(Superview, control))
				return;

			HideNativeContent();

			var bounds = control.Bounds;
			if (Frame != bounds)
				Frame = bounds;

			if (_measuredWidth != bounds.Width)
			{
				_measuredWidth = bounds.Width;
				var size = indicator.Measure(bounds.Width, double.PositiveInfinity);
				_indicatorSize = new CGSize(size.Width, size.Height);
			}

			// UIRefreshControl grows from the top of the content as it is pulled; its own spinner is centered in it.
			var x = (bounds.Width - _indicatorSize.Width) / 2;
			var y = (bounds.Height - _indicatorSize.Height) / 2;
			indicator.Arrange(new Rect(x, y, _indicatorSize.Width, _indicatorSize.Height));

			var refreshing = control.Refreshing;
			var scrollView = control.Superview as UIScrollView;
			// The control's height stays constant while pulling, so measure the overscroll of the scroll view instead.
			var overscroll = GetOverscroll(scrollView);

			UpdateSettling(scrollView, refreshing, overscroll);

			// UIKit hides the control when refreshing ends but can leave its frame expanded.
			var active = refreshing || (!_settling && !control.Hidden);
			var pull = refreshing ? RefreshThreshold : _settling ? 0d : overscroll;
			var progress = pull / RefreshThreshold;

			Alpha = active ? 1f : 0f;

			if (progress != _lastProgress || refreshing != _lastRefreshing || active != _lastActive)
			{
				_lastProgress = progress;
				_lastRefreshing = refreshing;
				_lastActive = active;
				_onChanged?.Invoke(progress, refreshing, active);
			}
		}

		// When refreshing ends UIKit resets the inset and animates the content back, which looks like a shrinking pull,
		// so report Idle until a new pull starts: a new touch, refreshing again, or an overscroll once the content has
		// been at rest for a while or the settle animation should have finished. UIKit can briefly report no overscroll
		// at the start of the animation, so a single sample at rest does not end it.
		void UpdateSettling(UIScrollView? scrollView, bool refreshing, double overscroll)
		{
			var touching = scrollView is not null && (scrollView.Tracking || scrollView.Dragging);
			var now = DateTime.UtcNow;

			if (_wasRefreshing && !refreshing)
			{
				_settling = true;
				_settleTouchActive = touching;
				_settleRestSince = null;
				_settleStart = now;
			}
			_wasRefreshing = refreshing;

			if (!_settling)
				return;

			var newTouch = touching && !_settleTouchActive;
			if (!touching)
				_settleTouchActive = false;

			var newPull = false;
			if (overscroll > 0)
			{
				newPull = now - _settleRestSince > SettleRestTime || now - _settleStart > SettleTimeout;
				_settleRestSince = null;
			}
			else
			{
				_settleRestSince ??= now;
			}

			if (refreshing || scrollView is null || newTouch || newPull)
				_settling = false;
		}

		void ResetSettling()
		{
			_settling = false;
			_wasRefreshing = false;
		}

		static readonly TimeSpan SettleRestTime = TimeSpan.FromMilliseconds(150);
		static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(1);

		static double GetOverscroll(UIScrollView? scrollView) =>
			scrollView is null ? 0d : Math.Max(0d, -(double)(scrollView.ContentOffset.Y + scrollView.AdjustedContentInset.Top));

		// UIKit does not expose the pull distance at which UIRefreshControl starts refreshing. On an iOS 26.5 simulator it
		// started as soon as the overscroll passed about 127 points, while the finger was still down, with held, slow and
		// fast pulls. Other versions and Mac Catalyst may differ, so treat it as an estimate.
		const double RefreshThreshold = 127;
	}
}
