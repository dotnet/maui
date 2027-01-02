using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;
using WebKit;

namespace Microsoft.Maui.Platform
{
	public class MauiRefreshView : MauiView
	{
		const string UseLegacyRefreshControlReuseSwitch = "Microsoft.Maui.Platform.iOS.UseLegacyRefreshControlReuse";

		readonly bool _useLegacyRefreshControlReuse;
		bool _isRefreshing;
		bool _isEnabled = true;
		bool _isRefreshEnabled = true;
		bool _originalAlwaysBounceVertical;
		bool _hasStoredAlwaysBounceVertical;
		bool _restoreScrollPosition;
		bool _startRefreshingOnLayout;
		bool _pendingRefreshQueued;
		bool _restartRefreshingOnLayout;
		nfloat _originalY;
		nfloat _refreshControlHeight;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		UIView _refreshControlParent;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		UIView? _contentView;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		IndicatorRefreshControl _refreshControl;

		/// <summary>Gets the native control currently used to handle pull-to-refresh.</summary>
		/// <remarks>
		/// <b>Breaking change:</b> On iOS and Mac Catalyst, swapping the content for another scroll view may replace this
		/// control by default, even without a custom indicator, so UIKit can initiate a refresh on the new scroll view.
		/// Subscriptions and changes made to a cached control after replacement do not reach the new control.
		/// Custom handlers can override
		/// <see cref="Handlers.RefreshViewHandler.OnRefreshControlReplaced(UIRefreshControl, UIRefreshControl)"/>
		/// to move subscriptions and reapply customizations.
		/// To keep the same native control, call
		/// <c>System.AppContext.SetSwitch("Microsoft.Maui.Platform.iOS.UseLegacyRefreshControlReuse", true)</c>
		/// at app startup. The setting is read when each native <see cref="MauiRefreshView"/> is created.
		/// With this compatibility switch, UIKit may not initiate a refresh after a content swap.
		/// </remarks>
		public UIRefreshControl RefreshControl => _refreshControl;

		WeakReference<UIScrollView>? _attachedScrollView;
		bool _attachViaRefreshControlProperty;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The handler passes a callback that only holds weak references.")]
		Action<UIRefreshControl, UIRefreshControl>? _refreshControlReplaced;

		/// <summary>
		/// Called with the previous and the new control when <see cref="RefreshControl"/> is replaced. It is stored
		/// by a native view, so it must not hold a strong reference to the handler or the virtual view.
		/// </summary>
		internal void SetRefreshControlReplacedCallback(Action<UIRefreshControl, UIRefreshControl>? callback) =>
			_refreshControlReplaced = callback;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The host is a native subview of _refreshControl and only holds weak references to virtual views.")]
		MauiRefreshIndicatorHost? _indicatorHost;

		internal MauiRefreshIndicatorHost? IndicatorHost => _indicatorHost;

		/// <summary>
		/// Shows <paramref name="indicator"/> instead of the native spinner, or restores the native spinner when null.
		/// </summary>
		/// <param name="indicator">The cross-platform view to show, or null to restore the native spinner.</param>
		/// <param name="mauiContext">The context used to create the indicator's platform view.</param>
		/// <param name="onChanged">
		/// Receives the estimated pull progress, whether the control is refreshing and whether the indicator is active.
		/// It is stored by a native view, so it must not hold a strong reference to the virtual view.
		/// </param>
		internal void SetCustomIndicator(IView? indicator, IMauiContext? mauiContext, Action<double, bool, bool>? onChanged)
		{
			if (indicator is null || mauiContext is null || onChanged is null)
			{
				_indicatorHost?.Detach();
				_indicatorHost = null;
				return;
			}

			_indicatorHost ??= new MauiRefreshIndicatorHost(_refreshControl);
			_indicatorHost.Attach(indicator, mauiContext, onChanged);
		}

		/// <summary>
		/// Restores the native content if <paramref name="indicator"/> is still the custom indicator, so a
		/// virtual view leaving a reused handler doesn't remove the indicator of the view that replaced it.
		/// </summary>
		internal void ClearCustomIndicator(IView indicator)
		{
			if (_indicatorHost is not null && ReferenceEquals(_indicatorHost.Indicator, indicator))
				SetCustomIndicator(null, null, null);
		}

		public MauiRefreshView()
		{
			_useLegacyRefreshControlReuse = AppContext.TryGetSwitch(UseLegacyRefreshControlReuseSwitch, out var enabled) && enabled;
			_refreshControl = new IndicatorRefreshControl();
			_refreshControlParent = this;
		}

		public bool IsRefreshing
		{
			get { return _isRefreshing; }
			set
			{
				_isRefreshing = value;
				_startRefreshingOnLayout = false;

				if (_isRefreshing != _refreshControl.Refreshing)
				{
					if (_isRefreshing)
					{
						// UIKit drops a refresh that begins before the view is in a window,
						// so on iOS it starts once, right after the first layout pass inside one
						if (Window is not null || OperatingSystem.IsMacCatalyst())
							StartRefreshing(positionIsFinal: true);
						else
							_startRefreshingOnLayout = true;
					}
					else
					{
						_refreshControl.EndRefreshing();

						// A user pull starts the control before IsRefreshing is set, so no position was stored;
						// UIKit settles the scroll view itself when it ends.
						if (_restoreScrollPosition)
						{
							_restoreScrollPosition = false;
							TryOffsetRefresh(this, IsRefreshing);
						}

						// The control may only be hidden here, without a content offset change to observe.
						_indicatorHost?.Sync();
					}
				}
			}
		}

		public override void MovedToWindow()
		{
			base.MovedToWindow();

			if (Window is not null && _startRefreshingOnLayout)
				SetNeedsLayout();

			// UIKit stops the spinner animation while the view is out of a window, but the control keeps refreshing
			if (Window is not null && _isRefreshing && _refreshControl.Refreshing && !OperatingSystem.IsMacCatalyst())
			{
				_restartRefreshingOnLayout = true;
				SetNeedsLayout();
			}
		}

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();

			if (_startRefreshingOnLayout && !_pendingRefreshQueued && Window is not null && _refreshControl.Superview is not null)
			{
				_pendingRefreshQueued = true;
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(StartPendingRefresh);
			}

			if (_restartRefreshingOnLayout && !_pendingRefreshQueued && Window is not null && _refreshControl.Superview is not null)
			{
				_pendingRefreshQueued = true;
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(RestartRefreshing);
			}
		}

		void RestartRefreshing()
		{
			_pendingRefreshQueued = false;

			if (!_restartRefreshingOnLayout || Handle == NativeHandle.Zero || Window is null || _refreshControl.Superview is null)
				return;

			_restartRefreshingOnLayout = false;

			if (_isRefreshing && _refreshControl.Refreshing && _refreshControlParent is UIScrollView scrollView)
			{
				var offset = scrollView.ContentOffset;

				// The spinner only animates again when the control begins from its resting position
				_refreshControl.EndRefreshing();
				scrollView.SetContentOffset(new CGPoint(offset.X, -scrollView.AdjustedContentInset.Top), false);
				_refreshControl.BeginRefreshing();
				scrollView.SetContentOffset(offset, false);
			}
		}

		void StartPendingRefresh()
		{
			_pendingRefreshQueued = false;

			if (!_startRefreshingOnLayout || Handle == NativeHandle.Zero || Window is null || _refreshControl.Superview is null)
				return;

			_startRefreshingOnLayout = false;

			if (!_refreshControl.Refreshing)
				StartRefreshing(positionIsFinal: false);
		}

		void StartRefreshing(bool positionIsFinal)
		{
			// Store the current scroll position when refresh starts
			StoreCurrentScrollPosition();

			// On the first layout an unscrolled position isn't final yet, so UIKit settles the scroll view itself when it ends
			_restoreScrollPosition = positionIsFinal || _originalY > 0;

			if (positionIsFinal)
			{
				TryOffsetRefresh(this, true);
				_refreshControl.BeginRefreshing();
				return;
			}

			var scrollView = _refreshControlParent as UIScrollView;
			var topInset = scrollView?.AdjustedContentInset.Top ?? 0;
			var restsAtInsetTop = scrollView is not null && topInset > 0 && scrollView.ContentOffset.Y <= -topInset + 0.5;

			// Offsetting before beginning doubles the offset when a deferred refresh starts
			_refreshControl.BeginRefreshing();

			if (restsAtInsetTop)
				scrollView!.SetContentOffset(new CGPoint(scrollView.ContentOffset.X, -topInset - _refreshControlHeight), true);
			else
				TryOffsetRefresh(this, true);
		}

		public void UpdateContent(IView? content, IMauiContext? mauiContext)
		{
			if (_refreshControlParent is not null)
			{
				TryRemoveRefresh(_refreshControlParent);
			}

			_contentView?.RemoveFromSuperview();

			if (content is not null && mauiContext is not null)
			{
				_contentView = content.ToPlatform(mauiContext);
				AddSubview(_contentView);
				TryInsertRefresh(_contentView);

				// While refresh is disabled nothing is inserted; re-enabling must attach to the new content.
				if (!ShouldAllowRefreshGesture)
					_refreshControlParent = _contentView;
			}

			_indicatorHost?.ScrollViewChanged();
		}

		bool TryOffsetRefresh(UIView view, bool refreshing)
		{
			if (view is UIScrollView scrollView)
			{
				// ContentOffset.Y < 0 means the scroll view is mid-pull (being dragged down for refresh).
				// Adjusting the offset here would fight the  bail out early.gesture 
				if (refreshing && scrollView.ContentOffset.Y < 0)
					return true;

				if (refreshing)
				{
					scrollView.SetContentOffset(new CGPoint(scrollView.ContentOffset.X, _originalY - _refreshControlHeight), true);
				}
				else
				{
					scrollView.ContentOffset = new CGPoint(scrollView.ContentOffset.X, _originalY);
				}

				return true;
			}

			if (view is WKWebView)
			{
				return true;
			}

			if (view.Subviews == null)
				return false;

			for (int i = 0; i < view.Subviews.Length; i++)
			{
				var control = view.Subviews[i];
				if (TryOffsetRefresh(control, refreshing))
					return true;
			}

			return false;
		}

		void StoreCurrentScrollPosition()
		{
			// _refreshControlParent is set to the innermost UIScrollView by TryInsertRefresh.
    		// If it's not a UIScrollView (unexpected), we leave _originalY as-is.
			if (_refreshControlParent is UIScrollView scrollView)
			{
				// If content fits entirely in the viewport, the offset is always 0.
				// Explicitly setting it here avoids capturing any floating-point noise.
				_originalY = (scrollView.ContentSize.Height <= scrollView.Bounds.Height) ? 0 : scrollView.ContentOffset.Y;
			}
		}

		bool TryRemoveRefresh(UIView view, int index = 0)
		{
			_refreshControlParent = view;
	
			_refreshControl.RemoveFromSuperview();

			if (view is UIScrollView scrollView)
			{
				// Only clear our own control; a scroll view the control was never attached to may have its own.
				if (ReferenceEquals(scrollView.RefreshControl, _refreshControl))
					scrollView.RefreshControl = null;

				if (_hasStoredAlwaysBounceVertical)
				{
					// Restore only while the value still matches the override applied by RefreshView.
					// The wrapped control may have updated its own scrolling policy in the meantime.
					if (scrollView.AlwaysBounceVertical)
					{
						scrollView.AlwaysBounceVertical = _originalAlwaysBounceVertical;
					}

					_hasStoredAlwaysBounceVertical = false;
				}

				return true;
			}

			if (view.Subviews == null)
				return false;

			for (int i = 0; i < view.Subviews.Length; i++)
			{
				var control = view.Subviews[i];
				if (TryRemoveRefresh(control, i))
					return true;
			}

			return false;
		}

		bool TryInsertRefresh(UIView view, int index = 0)
		{
			if (!ShouldAllowRefreshGesture)
			{
				return false;
			}

			_refreshControlParent = view;
 
			if (view is UIScrollView scrollView)
			{
				// Store the original value before attaching the refresh control.
				if (!_hasStoredAlwaysBounceVertical)
				{
					_originalAlwaysBounceVertical = scrollView.AlwaysBounceVertical;
					_hasStoredAlwaysBounceVertical = true;
				}

				// A UIRefreshControl that was attached to another scroll view no longer starts refreshing, and
				// inserting one as a subview after the view is in a navigation controller doesn't work either.
				var replaced = !_useLegacyRefreshControlReuse && AttachedToOtherScrollView(scrollView);
				if (replaced)
				{
					ReplaceRefreshControl();
					_attachViaRefreshControlProperty = true;
				}

				if (!_useLegacyRefreshControlReuse)
					_attachedScrollView = new WeakReference<UIScrollView>(scrollView);

				if (_attachViaRefreshControlProperty || CanUseRefreshControlProperty())
					scrollView.RefreshControl = _refreshControl;
				else
					scrollView.InsertSubview(_refreshControl, index);

				//Setting the bounds so that the refresh control renders above the potential header
				_refreshControl.Bounds = new CGRect(
					_refreshControl.Bounds.X,
					-scrollView.ContentOffset.Y,
					_refreshControl.Bounds.Width,
					_refreshControl.Bounds.Height);

				scrollView.AlwaysBounceVertical = true;

				if (replaced && _isRefreshing)
					_refreshControl.BeginRefreshing();

				_originalY = scrollView.ContentOffset.Y;
				_refreshControlHeight = _refreshControl.Frame.Size.Height;

				return true;
			}

			if (view is WKWebView webView)
			{
				if (!_useLegacyRefreshControlReuse)
					_attachedScrollView = new WeakReference<UIScrollView>(webView.ScrollView);
				webView.ScrollView.InsertSubview(_refreshControl, index);
				return true;
			}

			if (view.Subviews == null)
				return false;

			for (int i = 0; i < view.Subviews.Length; i++)
			{
				var control = view.Subviews[i];
				if (TryInsertRefresh(control, i))
					return true;
			}

			return false;
		}

		bool AttachedToOtherScrollView(UIScrollView scrollView) =>
			_attachedScrollView is not null &&
			(!_attachedScrollView.TryGetTarget(out var attached) || !ReferenceEquals(attached, scrollView));

		void ReplaceRefreshControl()
		{
			var previous = _refreshControl;
			previous.RemoveFromSuperview();

			if (_attachedScrollView is not null && _attachedScrollView.TryGetTarget(out var previousScrollView) &&
				ReferenceEquals(previousScrollView.RefreshControl, previous))
			{
				previousScrollView.RefreshControl = null;
			}

			_refreshControl = new IndicatorRefreshControl
			{
				AccessibilityIdentifier = previous.AccessibilityIdentifier,
				AttributedTitle = previous.AttributedTitle,
				BackgroundColor = previous.BackgroundColor,
				Enabled = previous.Enabled,
			};
			if (previous.ExplicitTintColor is UIColor tintColor)
				_refreshControl.TintColor = tintColor;

			_indicatorHost?.SetRefreshControl(_refreshControl);
			_refreshControlReplaced?.Invoke(previous, _refreshControl);
		}

		public void UpdateIsEnabled(bool isRefreshViewEnabled)
		{
			_isEnabled = isRefreshViewEnabled;
			UpdateRefreshGesture();
		}

		public void UpdateIsRefreshEnabled(bool isRefreshEnabled)
		{
			_isRefreshEnabled = isRefreshEnabled;
			UpdateRefreshGesture();
		}

		void UpdateRefreshGesture()
		{
			if (ShouldAllowRefreshGesture)
			{
				if (!IsRefreshing)
				{
					TryInsertRefresh(_refreshControlParent);
				}
			}
			else
			{
				if (IsRefreshing)
				{
					IsRefreshing = false;
				}
				TryRemoveRefresh(_refreshControlParent);
			}
		}

		bool ShouldAllowRefreshGesture =>
			_isEnabled && _isRefreshEnabled;

		bool CanUseRefreshControlProperty() =>
			this.GetNavigationController()?.NavigationBar?.PrefersLargeTitles ?? true;

		internal sealed class IndicatorRefreshControl : UIRefreshControl
		{
			internal WeakReference<MauiRefreshIndicatorHost>? IndicatorHost { get; set; }

			// UIKit's getter resolves inherited tint, so remember only the tint assigned to this control.
			internal UIColor? ExplicitTintColor { get; private set; }

			public override UIColor? TintColor
			{
				get => base.TintColor;
				set
				{
					ExplicitTintColor = value;
					base.TintColor = value;
				}
			}

			public override void LayoutSubviews()
			{
				base.LayoutSubviews();
				if (IndicatorHost?.TryGetTarget(out var host) == true)
					host.HideNativeContent();
			}

			public override void SubviewAdded(UIView view)
			{
				base.SubviewAdded(view);
				if (IndicatorHost?.TryGetTarget(out var host) == true)
					host.TrackNativeSubview(view);
			}

			public override void WillRemoveSubview(UIView view)
			{
				base.WillRemoveSubview(view);
				if (IndicatorHost?.TryGetTarget(out var host) == true)
					host.UntrackNativeSubview(view);
			}
		}
	}
}
