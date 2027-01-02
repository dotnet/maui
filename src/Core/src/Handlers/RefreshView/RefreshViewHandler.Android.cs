using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers
{
	public partial class RefreshViewHandler : ViewHandler<IRefreshView, MauiSwipeRefreshLayout>
	{
		internal const string DeferRefreshCallbacksSwitch = "Microsoft.Maui.Platform.Android.RefreshView.DeferRefreshCallbacks";

		protected override MauiSwipeRefreshLayout CreatePlatformView()
		{
			return new MauiSwipeRefreshLayout(Context);
		}

		public override void SetVirtualView(IView view)
		{
			base.SetVirtualView(view);
			PlatformView.CrossPlatformLayout = VirtualView as ICrossPlatformLayout;
		}

		protected override void ConnectHandler(MauiSwipeRefreshLayout platformView)
		{
			base.ConnectHandler(platformView);
			platformView.Refresh += OnSwipeRefresh;
		}

		void OnSwipeRefresh(object? sender, EventArgs e)
		{
			if (VirtualView is not { } refreshView || PlatformView is not { } platformView)
				return;

			if (AppContext.TryGetSwitch(DeferRefreshCallbacksSwitch, out var enabled) && enabled)
				PostRefresh(refreshView, platformView);
			else
				refreshView.IsRefreshing = true;
		}

		void PostRefresh(IRefreshView refreshView, MauiSwipeRefreshLayout platformView)
		{
			IElementHandler handler = this;
			// SwipeRefreshLayout can notify while its parent's draw pass is still using the child list.
			platformView.Post(() =>
			{
				if (!ReferenceEquals(handler.VirtualView, refreshView) || !ReferenceEquals(handler.PlatformView, platformView))
					return;

				if (refreshView.IsEnabled && refreshView.IsRefreshEnabled)
					refreshView.IsRefreshing = true;
				else
					handler.UpdateValue(nameof(IRefreshView.IsRefreshing));
			});
		}

		protected override void DisconnectHandler(MauiSwipeRefreshLayout platformView)
		{
			// If we're being disconnected from the xplat element, then we should no longer be managing its children
			platformView.Refresh -= OnSwipeRefresh;
			platformView.UpdateContent(null, null);
			base.DisconnectHandler(platformView);
		}

		static void UpdateContent(IRefreshViewHandler handler) =>
			handler.PlatformView.UpdateContent(handler.VirtualView.Content, handler.MauiContext);

		static void UpdateRefreshColor(IRefreshViewHandler handler)
		{
			if (handler.VirtualView.RefreshColor == null)
				return;

			var color = handler.VirtualView.RefreshColor.ToColor()?.ToInt();

			if (color != null)
				handler.PlatformView.SetColorSchemeColors(color.Value);
		}

		static void UpdateBackground(IRefreshViewHandler handler)
		{
			if (handler.VirtualView.Background == null)
				return;

			var color = handler.VirtualView.Background.ToColor()?.ToInt();
			if (color != null)
				handler.PlatformView.SetProgressBackgroundColorSchemeColor(color.Value);
		}

		public static void MapBackground(IRefreshViewHandler handler, IView view)
			=> UpdateBackground(handler);

		public static void MapIsRefreshing(IRefreshViewHandler handler, IRefreshView refreshView)
			=> handler.PlatformView.Refreshing = handler.VirtualView.IsRefreshing;

		public static void MapContent(IRefreshViewHandler handler, IRefreshView refreshView)
			=> UpdateContent(handler);

		public static void MapRefreshColor(IRefreshViewHandler handler, IRefreshView refreshView)
			=> UpdateRefreshColor(handler);

		internal static void MapIsRefreshEnabled(IRefreshViewHandler handler, IRefreshView refreshView)
			=> handler.PlatformView.RefreshEnabled = handler.VirtualView.IsRefreshEnabled;

		public static void MapIsEnabled(IRefreshViewHandler handler, IRefreshView refreshView)
			=> handler.PlatformView.Enabled = handler.VirtualView.IsEnabled;
	}
}
