#nullable enable
using System;
using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Controls
{
	public partial class RefreshView
	{
		// The handler clears PlatformView before the virtual view is told it's disconnecting, so remember
		// which native view hosts the indicator.
		WeakReference<MauiRefreshView>? _indicatorPlatformHost;

		partial void ConnectPlatformIndicator()
		{
			if (Handler?.PlatformView is MauiRefreshView refreshView && Handler.MauiContext is IMauiContext context && _indicatorView is View view)
			{
				_indicatorPlatformHost = new WeakReference<MauiRefreshView>(refreshView);
				// The callback is stored by a native view; a weak reference avoids a cycle back to this RefreshView.
				var weakThis = new WeakReference<RefreshView>(this);
				refreshView.SetCustomIndicator(view, context, (progress, refreshing, active) =>
				{
					if (weakThis.TryGetTarget(out var target))
						target.OnPlatformIndicatorChanged(progress, refreshing, active, supportsArmed: false);
				});
			}
		}

		partial void DisconnectPlatformIndicator()
		{
			if (_indicatorPlatformHost is not null && _indicatorPlatformHost.TryGetTarget(out var refreshView) && _indicatorView is View view)
				refreshView.ClearCustomIndicator(view);
			_indicatorPlatformHost = null;
		}
	}
}
