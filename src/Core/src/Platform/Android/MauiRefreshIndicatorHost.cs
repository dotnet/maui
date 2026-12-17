using System;
using Android.Content;
using Android.Views;
using Microsoft.Maui.Graphics;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Hosts a custom pull-to-refresh indicator in the <see cref="MauiSwipeRefreshLayout"/> overlay.
	/// </summary>
	/// <remarks>
	/// Only created when a custom indicator is requested. The native SwipeRefreshLayout keeps driving the
	/// whole gesture (nested scrolling, touch interception, thresholds and animations); its spinner is made
	/// transparent and this host mirrors the spinner's position and scale onto the custom indicator.
	/// The host lives in the layout's <see cref="ViewGroupOverlay"/> rather than as a child, so it never becomes
	/// SwipeRefreshLayout's scroll target, receives no touches and is not part of the accessibility tree.
	/// </remarks>
	internal sealed class MauiRefreshIndicatorHost : ViewGroup
	{
		readonly MauiSwipeRefreshLayout _refreshLayout;
		readonly AView _circle;
		readonly float _originalCircleAlpha;
		readonly Listener _listener;
		IView? _indicator;
		Action<double, bool, bool>? _onChanged;
		Size _indicatorSize;
		bool _isAttachedToOverlay;
		bool _wasRefreshing;
		bool _layoutPosted;
		double _lastProgress = double.NaN;
		bool _lastRefreshing;
		bool _lastActive;

		public MauiRefreshIndicatorHost(Context context, MauiSwipeRefreshLayout refreshLayout, AView circle) : base(context)
		{
			_refreshLayout = refreshLayout;
			_circle = circle;
			_originalCircleAlpha = circle.Alpha;
			_listener = new Listener(this);
			ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
			Alpha = 0;
		}

		internal IView? Indicator => _indicator;

		internal AView? IndicatorPlatformView => _indicator?.Handler?.PlatformView as AView;

		internal void Attach(IView indicator, IMauiContext mauiContext, Action<double, bool, bool> onChanged)
		{
			_onChanged = onChanged;
			// Report the current state to the new callback even if it hasn't changed natively.
			_lastProgress = double.NaN;

			if (!ReferenceEquals(_indicator, indicator))
			{
				RemoveAllViews();
				_indicator = indicator;
				var platformView = indicator.ToPlatform(mauiContext);
				// Creating the platform view runs template code, which can detach or replace this indicator.
				if (!ReferenceEquals(_indicator, indicator))
					return;
				platformView.RemoveFromParent();
				AddView(platformView);
				// Loaded can clear or replace the indicator when the overlay is already attached.
				if (!ReferenceEquals(_indicator, indicator))
					return;
			}

			if (!_isAttachedToOverlay && _refreshLayout.Overlay is ViewGroupOverlay overlay)
			{
				// Publish attachment before adding the host, which can raise Loaded on its children.
				_isAttachedToOverlay = true;
				_circle.Alpha = 0;
				_refreshLayout.AddOnAttachStateChangeListener(_listener);
				if (_refreshLayout.IsAttachedToWindow)
					RegisterPreDraw();
				overlay.Add(this);
			}

			_refreshLayout.RequestLayout();
		}

		internal void Detach()
		{
			if (_isAttachedToOverlay)
			{
				_isAttachedToOverlay = false;
				UnregisterPreDraw();
				_refreshLayout.RemoveOnAttachStateChangeListener(_listener);
				(_refreshLayout.Overlay as ViewGroupOverlay)?.Remove(this);
				_circle.Alpha = _originalCircleAlpha;
			}

			RemoveAllViews();
			_indicator = null;
			_onChanged = null;
			_refreshLayout.RequestLayout();
		}

		internal void MeasureIndicator(int widthMeasureSpec)
		{
			var width = MeasureSpec.GetSize(widthMeasureSpec);
			var widthDp = Context.FromPixels(width);
			_indicatorSize = _indicator?.Measure(widthDp, double.PositiveInfinity) ?? Size.Zero;

			var height = (int)Context.ToPixels(_indicatorSize.Height);
			Measure(MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly), MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly));
		}

		internal void LayoutIndicator(int width)
		{
			// Rest position is fully above the layout's top edge (clipped); TranslationY reveals it.
			var height = MeasuredHeight;
			Layout(0, -height, width, 0);
			Sync();
		}

		protected override void OnLayout(bool changed, int l, int t, int r, int b)
		{
			if (_indicator is null)
				return;

			var widthDp = Context.FromPixels(r - l);
			_indicator.Arrange(new Rect(0, 0, widthDp, _indicatorSize.Height));
		}

		public override void RequestLayout()
		{
			base.RequestLayout();

			// Overlay children have no layout parent, so forward to the refresh layout which measures
			// and arranges this host explicitly. If it is mid-layout, coalesce into a posted request.
			if (_refreshLayout is null || !_isAttachedToOverlay)
				return;

			if (!_refreshLayout.IsInLayout)
			{
				_refreshLayout.RequestLayout();
			}
			else if (!_layoutPosted)
			{
				_layoutPosted = true;
				_refreshLayout.Post(() =>
				{
					_layoutPosted = false;
					if (_isAttachedToOverlay)
						_refreshLayout.RequestLayout();
				});
			}
		}

		void RegisterPreDraw()
		{
			var observer = _refreshLayout.ViewTreeObserver;
			if (observer is not null && observer.IsAlive)
			{
				observer.RemoveOnPreDrawListener(_listener);
				observer.AddOnPreDrawListener(_listener);
			}
		}

		void UnregisterPreDraw()
		{
			var observer = _refreshLayout.ViewTreeObserver;
			if (observer is not null && observer.IsAlive)
				observer.RemoveOnPreDrawListener(_listener);
		}

		internal void Sync()
		{
			if (!_isAttachedToOverlay)
				return;

			var start = _refreshLayout.ProgressViewStartOffset;
			var end = _refreshLayout.ProgressViewEndOffset;
			var slingshot = Math.Max(1, end - start);

			// reset() hides the spinner (GONE) without restoring Top, so visibility gates the offset.
			var active = _circle.Visibility == ViewStates.Visible;
			var refreshing = _refreshLayout.Refreshing;
			var offset = active ? Math.Max(0, _circle.Top - start) : 0;
			var progress = (double)offset / slingshot;

			if (refreshing)
				_wasRefreshing = true;
			else if (!active)
				_wasRefreshing = false;

			var completingOrStarting = active && (refreshing || _wasRefreshing);

			// Pulled past the threshold: SwipeRefreshLayout's scale saturates at 1 exactly when the drag
			// distance reaches the trigger distance.
			if (active && !refreshing && !_wasRefreshing && _circle.ScaleX >= 1f)
				progress = Math.Max(progress, 1d);

			var height = MeasuredHeight;
			var restTop = Math.Max(0, end);
			var translation = (float)((height + restTop) * (double)offset / slingshot);
			var alpha = !active ? 0f : completingOrStarting ? Math.Clamp(_circle.ScaleX, 0f, 1f) : 1f;

			if (TranslationY != translation)
				TranslationY = translation;
			if (Alpha != alpha)
				Alpha = alpha;

			var reportedRefreshing = refreshing;
			var reportedActive = active;
			if (progress != _lastProgress || reportedRefreshing != _lastRefreshing || reportedActive != _lastActive)
			{
				_lastProgress = progress;
				_lastRefreshing = reportedRefreshing;
				_lastActive = reportedActive;
				_onChanged?.Invoke(progress, reportedRefreshing, reportedActive);
			}
		}

		sealed class Listener : Java.Lang.Object, ViewTreeObserver.IOnPreDrawListener, IOnAttachStateChangeListener
		{
			readonly WeakReference<MauiRefreshIndicatorHost> _host;

			public Listener(MauiRefreshIndicatorHost host) => _host = new WeakReference<MauiRefreshIndicatorHost>(host);

			public bool OnPreDraw()
			{
				if (_host.TryGetTarget(out var host))
					host.Sync();
				return true;
			}

			public void OnViewAttachedToWindow(AView? attachedView)
			{
				if (_host.TryGetTarget(out var host))
					host.RegisterPreDraw();
			}

			public void OnViewDetachedFromWindow(AView? detachedView)
			{
				if (_host.TryGetTarget(out var host))
					host.UnregisterPreDraw();
			}
		}
	}
}
