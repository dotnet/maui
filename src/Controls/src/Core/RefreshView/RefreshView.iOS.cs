#nullable enable
using System;
using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Controls
{
	public partial class RefreshView
	{
		partial void ConnectPlatformIndicator()
		{
			if (Handler?.PlatformView is MauiRefreshView refreshView && Handler.MauiContext is IMauiContext context && _indicatorView is View view)
			{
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
			if (Handler?.PlatformView is MauiRefreshView refreshView)
				refreshView.SetCustomIndicator(null, null, null);
		}
	}
}
