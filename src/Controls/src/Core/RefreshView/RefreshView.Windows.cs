#nullable disable
using System;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Controls
{
	public partial class RefreshView
	{
		// The handler clears PlatformView before the virtual view is told it's disconnecting, so remember
		// which native host shows the indicator.
		WeakReference<MauiRefreshIndicatorHost> _indicatorPlatformHost;

		public static void MapRefreshPullDirection(RefreshViewHandler handler, RefreshView refreshView)
			=> MapRefreshPullDirection((IRefreshViewHandler)handler, refreshView);

		public static void MapRefreshPullDirection(IRefreshViewHandler handler, RefreshView refreshView) =>
			Platform.RefreshViewExtensions.UpdateRefreshPullDirection(handler.PlatformView, refreshView);

		partial void ConnectPlatformIndicator()
		{
			if (Handler?.PlatformView is RefreshContainer container && Handler.MauiContext is IMauiContext context && _indicatorView is View view)
			{
				// Record the host before attaching, so template code that runs while the indicator is created or reacts to
				// its state can remove the indicator again.
				var host = MauiRefreshIndicatorHost.GetOrCreate(container);
				_indicatorPlatformHost = new WeakReference<MauiRefreshIndicatorHost>(host);
				// The callback is stored by a native view; a weak reference avoids a cycle back to this RefreshView.
				var weakThis = new WeakReference<RefreshView>(this);
				host.Attach(view, context, (progress, refreshing, active) =>
				{
					if (weakThis.TryGetTarget(out var target))
						target.OnPlatformIndicatorChanged(progress, refreshing, active, supportsArmed: true);
				});
				host.ReportCurrentState();
			}
		}

		partial void DisconnectPlatformIndicator()
		{
			if (_indicatorPlatformHost is not null && _indicatorPlatformHost.TryGetTarget(out var host) && _indicatorView is View view)
				host.Detach(view);
			_indicatorPlatformHost = null;
		}
	}
}
