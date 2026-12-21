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
		internal const string PaintBackgroundOnContainerSwitch = "Microsoft.Maui.Platform.iOS.RefreshView.PaintBackgroundOnContainer";

		internal bool PaintBackgroundOnContainer { get; } =
			AppContext.TryGetSwitch(PaintBackgroundOnContainerSwitch, out var enabled) && enabled;

		internal UIColor? DefaultContainerBackgroundColor { get; set; }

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
		UIRefreshControl _refreshControl;
		public UIRefreshControl RefreshControl => _refreshControl;

		public MauiRefreshView()
		{
			_refreshControl = new UIRefreshControl();
			// UIRefreshControl throws when it is attached to a scroll view in the Mac idiom.
			_refreshControl.UsePadIdiomInMacIdiom();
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
			}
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
				if (CanUseRefreshControlProperty())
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

				if (CanUseRefreshControlProperty())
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

				_originalY = scrollView.ContentOffset.Y;
				_refreshControlHeight = _refreshControl.Frame.Size.Height;

				return true;
			}

			if (view is WKWebView webView)
			{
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
	}
}
