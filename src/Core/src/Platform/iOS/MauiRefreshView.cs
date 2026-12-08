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
		bool _isRefreshing;
		bool _isEnabled = true;
		bool _isRefreshEnabled = true;
		bool _originalAlwaysBounceVertical;
		bool _hasStoredAlwaysBounceVertical;
		bool _restoreScrollPosition;
		nfloat _originalY;
		nfloat _refreshControlHeight;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		UIView _refreshControlParent;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		UIView? _contentView;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		UIRefreshControl _refreshControl;
		public UIRefreshControl RefreshControl => _refreshControl;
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
			_refreshControl = new UIRefreshControl();
			_refreshControlParent = this;
		}

		public bool IsRefreshing
		{
			get { return _isRefreshing; }
			set
			{
				_isRefreshing = value;

				if (_isRefreshing != _refreshControl.Refreshing)
				{
					if (_isRefreshing)
					{
						// Store the current scroll position when refresh starts
						StoreCurrentScrollPosition();
						_restoreScrollPosition = true;
						TryOffsetRefresh(this, IsRefreshing);
						_refreshControl.BeginRefreshing();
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
