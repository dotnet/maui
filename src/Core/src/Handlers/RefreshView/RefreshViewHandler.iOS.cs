using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class RefreshViewHandler : ViewHandler<IRefreshView, MauiRefreshView>
	{
		readonly MauiRefreshViewProxy _proxy = new();

		protected override MauiRefreshView CreatePlatformView()
		{
			return new MauiRefreshView
			{
				CrossPlatformLayout = VirtualView as ICrossPlatformLayout
			};
		}

		public override void SetVirtualView(IView view)
		{
			base.SetVirtualView(view);

			_ = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			_ = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");

			PlatformView.View = view;
			PlatformView.CrossPlatformLayout = VirtualView as ICrossPlatformLayout;
		}

		protected override void ConnectHandler(MauiRefreshView platformView)
		{
			_proxy.Connect(this, VirtualView, platformView);

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(MauiRefreshView platformView)
		{
			_proxy.Disconnect(platformView);
			platformView.CrossPlatformLayout = null;
			platformView.RemoveFromSuperview();

			base.DisconnectHandler(platformView);
		}

		/// <summary>Called when the native refresh control is replaced, before the new control is attached to scroll content.</summary>
		/// <param name="previous">The detached refresh control.</param>
		/// <param name="current">The replacement refresh control.</param>
		/// <remarks>
		/// Override this method to remove native event subscriptions from <paramref name="previous"/>
		/// and add them to <paramref name="current"/>, or to reapply native customizations.
		/// </remarks>
		protected virtual void OnRefreshControlReplaced(UIRefreshControl previous, UIRefreshControl current)
		{
		}

		public static void MapBackground(IRefreshViewHandler handler, IRefreshView view)
		{
			var platformView = handler.PlatformView;
			if (!platformView.PaintBackgroundOnContainer)
			{
				platformView.RefreshControl.UpdateBackground(view);
				return;
			}

			var background = view.Background;
			if (background.IsNullOrEmpty())
			{
				platformView.RemoveBackgroundLayer();
				platformView.BackgroundColor = platformView.DefaultContainerBackgroundColor;
			}
			else
			{
				platformView.UpdateBackground(background, view as IButtonStroke);
			}
		}

		public static void MapIsRefreshing(IRefreshViewHandler handler, IRefreshView refreshView)
			=> handler.PlatformView.IsRefreshing = handler.VirtualView.IsRefreshing;

		public static void MapContent(IRefreshViewHandler handler, IRefreshView refreshView)
			=> UpdateContent(handler);

		public static void MapRefreshColor(IRefreshViewHandler handler, IRefreshView refreshView)
			=> UpdateRefreshColor(handler);

		internal static void MapIsRefreshEnabled(IRefreshViewHandler handler, IRefreshView refreshView)
			=> handler.PlatformView.UpdateIsRefreshEnabled(refreshView.IsRefreshEnabled);

		public static void MapIsEnabled(IRefreshViewHandler handler, IRefreshView refreshView)
		{
			handler.PlatformView!.UpdateIsEnabled(refreshView.IsEnabled);

			// Also funnel through the base handler's IsEnabled mapping so UserInteractionEnabled
			// stays correctly derived from both IsEnabled and InputTransparent.
			ViewHandler.MapIsEnabled(handler, refreshView);
		}

		static void UpdateContent(IRefreshViewHandler handler)
		{
			if (handler.VirtualView is IContentView cv && cv.PresentedContent is IView view)
			{
				handler.PlatformView.UpdateContent(view, handler.MauiContext);
			}
			else
			{
				handler.PlatformView.UpdateContent(handler.VirtualView.Content, handler.MauiContext);
			}

		}

		static void UpdateRefreshColor(IRefreshViewHandler handler)
		{
			var color = handler.VirtualView?.RefreshColor?.ToColor()?.ToPlatform();

			if (color != null)
				handler.PlatformView.RefreshControl.TintColor = color;
		}

		class MauiRefreshViewProxy
		{
			WeakReference<IRefreshView>? _virtualView;
			WeakReference<RefreshViewHandler>? _handler;

			IRefreshView? VirtualView => _virtualView is not null && _virtualView.TryGetTarget(out var v) ? v : null;

			public void Connect(RefreshViewHandler handler, IRefreshView virtualView, MauiRefreshView platformView)
			{
				_virtualView = new(virtualView);
				_handler = new(handler);
				platformView.RefreshControl.ValueChanged += OnRefresh;
				platformView.SetRefreshControlReplacedCallback(OnRefreshControlReplaced);
			}

			public void Disconnect(MauiRefreshView platformView)
			{
				_virtualView = null;
				_handler = null;
				platformView.RefreshControl.ValueChanged -= OnRefresh;
				platformView.SetRefreshControlReplacedCallback(null);
			}

			void OnRefreshControlReplaced(UIRefreshControl previous, UIRefreshControl current)
			{
				previous.ValueChanged -= OnRefresh;
				current.ValueChanged += OnRefresh;

				if (_handler is not null && _handler.TryGetTarget(out var handler) && handler.VirtualView is not null)
				{
					handler.UpdateValue(nameof(IRefreshView.Background));
					handler.UpdateValue(nameof(IRefreshView.RefreshColor));
					handler.OnRefreshControlReplaced(previous, current);
				}
			}

			void OnRefresh(object? sender, EventArgs e)
			{
				if (VirtualView is IRefreshView virtualView)
					virtualView.IsRefreshing = true;
			}
		}
	}
}
