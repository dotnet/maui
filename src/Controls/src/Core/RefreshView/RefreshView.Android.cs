#nullable enable
using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Controls
{
	public partial class RefreshView
	{
		partial void ConnectPlatformIndicator()
		{
			if (Handler?.PlatformView is MauiSwipeRefreshLayout layout && Handler.MauiContext is IMauiContext context && _indicatorView is View view)
				layout.SetCustomIndicator(view, context, (progress, refreshing, active) => OnPlatformIndicatorChanged(progress, refreshing, active, supportsArmed: true));
		}

		partial void DisconnectPlatformIndicator()
		{
			if (Handler?.PlatformView is MauiSwipeRefreshLayout layout)
				layout.SetCustomIndicator(null, null, null);
		}
	}
}
