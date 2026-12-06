#if MACCATALYST
using System;
using System.Linq;
using System.Text;
using UIKit;

namespace Microsoft.Maui.DeviceTests
{
	// TEMPORARY CI bisection diagnostics for the Catalyst leak investigation (PR #41344).
	static class CatalystLeakDiagnostics
	{
		internal static void Dump(string tag)
		{
			try
			{
				var sb = new StringBuilder();
				sb.Append("LEAKDIAG ").Append(tag).Append(':');
				foreach (var scene in UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIWindowScene>())
				{
					sb.Append(" scene=").Append(scene.Handle).Append('/').Append(scene.ActivationState);
					foreach (var window in scene.Windows)
					{
						sb.Append(" [win ").Append(window.GetType().Name).Append(' ').Append(window.Handle)
							.Append(" hidden=").Append(window.Hidden).Append(" key=").Append(window.IsKeyWindow)
							.Append(" level=").Append(window.WindowLevel)
							.Append(" root=").Append(window.RootViewController?.GetType().Name);
						var vc = window.RootViewController;
						while (vc?.PresentedViewController is { } presented)
						{
							sb.Append(" -> ").Append(presented.GetType().Name).Append(' ').Append(presented.Handle)
								.Append(presented.IsBeingDismissed ? "(dismissing)" : "");
							vc = presented;
						}
						var focused = UIFocusSystem.Create(window)?.FocusedItem;
						if (focused is not null)
							sb.Append(" focused=").Append(focused.GetType().Name);
						sb.Append(" subviews=").Append(string.Join(",", window.Subviews.Select(v => v.GetType().Name)));
						sb.Append(']');
					}
				}
				Console.WriteLine(sb.ToString());
			}
			catch (Exception ex)
			{
				Console.WriteLine($"LEAKDIAG {tag}: failed {ex.GetType().Name}: {ex.Message}");
			}
		}
	}
}
#endif
