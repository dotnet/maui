using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Android.Views;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Devices
{
	partial class HapticFeedbackImplementation : IHapticFeedback
	{
		public bool IsSupported => true;

		public void Perform(HapticFeedbackType type)
		{
			Permissions.EnsureDeclared<Permissions.Vibrate>();

			try
			{
				ActivityStateManager.Default.GetCurrentActivity()?.Window?.DecorView?.PerformHapticFeedback(ConvertType(type));
			}
			catch (Exception ex)
			{
				Debug.WriteLine($"HapticFeedback Exception: {ex.Message}");
			}
		}

		// The system maps each constant to a vibration effect that the device maker tuned:
		// ContextClick and SegmentTick play a tick, VirtualKey and Confirm a click,
		// LongPress a heavy click and Reject a double click.
		internal static FeedbackConstants ConvertType(HapticFeedbackType type) =>
			type switch
			{
				HapticFeedbackType.LongPress => FeedbackConstants.LongPress,
				HapticFeedbackType.Selection => OperatingSystem.IsAndroidVersionAtLeast(34)
					? FeedbackConstants.SegmentTick
					: FeedbackConstants.ContextClick,
				HapticFeedbackType.Success => OperatingSystem.IsAndroidVersionAtLeast(30)
					? FeedbackConstants.Confirm
					: FeedbackConstants.VirtualKey,
				HapticFeedbackType.Warning => FeedbackConstants.LongPress,
				HapticFeedbackType.Error => OperatingSystem.IsAndroidVersionAtLeast(30)
					? FeedbackConstants.Reject
					: FeedbackConstants.LongPress,
				HapticFeedbackType.MediumImpact => FeedbackConstants.VirtualKey,
				HapticFeedbackType.HeavyImpact => FeedbackConstants.LongPress,
				HapticFeedbackType.RigidImpact => FeedbackConstants.VirtualKey,
				_ => FeedbackConstants.ContextClick
			};
	}
}
