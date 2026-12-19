using System;
using CoreHaptics;
using Microsoft.Maui.ApplicationModel;
using UIKit;

namespace Microsoft.Maui.Devices
{
	partial class HapticFeedbackImplementation : IHapticFeedback
	{
		static bool? isSupported;

		// Core Haptics reports whether the device has a Taptic Engine. Simulators, most iPads and Macs don't.
		public bool IsSupported =>
			isSupported ??= CHHapticEngine.GetHardwareCapabilities().SupportsHaptics || IsCoreHapticsUnsupportediPhone();

		// iPhone 7 and 7 Plus play UIKit feedback but predate Core Haptics, which reports no haptics on them.
		static bool IsCoreHapticsUnsupportediPhone()
		{
			try
			{
				return PlatformUtils.GetSystemLibraryProperty("hw.machine") is "iPhone9,1" or "iPhone9,2" or "iPhone9,3" or "iPhone9,4";
			}
			catch (InvalidOperationException)
			{
				return false;
			}
		}

		public void Perform(HapticFeedbackType type)
		{
			switch (type)
			{
				case HapticFeedbackType.Selection:
					Selection();
					break;
				case HapticFeedbackType.Success:
					Notification(UINotificationFeedbackType.Success);
					break;
				case HapticFeedbackType.Warning:
					Notification(UINotificationFeedbackType.Warning);
					break;
				case HapticFeedbackType.Error:
					Notification(UINotificationFeedbackType.Error);
					break;
				case HapticFeedbackType.LongPress:
				case HapticFeedbackType.MediumImpact:
					Impact(UIImpactFeedbackStyle.Medium);
					break;
				case HapticFeedbackType.HeavyImpact:
					Impact(UIImpactFeedbackStyle.Heavy);
					break;
				case HapticFeedbackType.SoftImpact:
					Impact(UIImpactFeedbackStyle.Soft);
					break;
				case HapticFeedbackType.RigidImpact:
					Impact(UIImpactFeedbackStyle.Rigid);
					break;
				default:
					Impact(UIImpactFeedbackStyle.Light);
					break;
			}
		}

		static void Impact(UIImpactFeedbackStyle style)
		{
			UIImpactFeedbackGenerator impact;
#if IOS17_5_OR_GREATER || MACCATALYST17_5_OR_GREATER
			if (OperatingSystem.IsIOSVersionAtLeast(17, 5) || OperatingSystem.IsMacCatalystVersionAtLeast(17, 5))
			{
				impact = UIImpactFeedbackGenerator.GetFeedbackGenerator(style, new UIView());
			}
			else
#endif
			{
				impact = new UIImpactFeedbackGenerator(style);
			}
			impact.Prepare();
			impact.ImpactOccurred();
			impact.Dispose();
		}

		static void Notification(UINotificationFeedbackType type)
		{
			UINotificationFeedbackGenerator notification;
#if IOS17_5_OR_GREATER || MACCATALYST17_5_OR_GREATER
			if (OperatingSystem.IsIOSVersionAtLeast(17, 5) || OperatingSystem.IsMacCatalystVersionAtLeast(17, 5))
			{
				notification = UINotificationFeedbackGenerator.GetFeedbackGenerator(new UIView());
			}
			else
#endif
			{
				notification = new UINotificationFeedbackGenerator();
			}
			notification.Prepare();
			notification.NotificationOccurred(type);
			notification.Dispose();
		}

		static void Selection()
		{
			UISelectionFeedbackGenerator selection;
#if IOS17_5_OR_GREATER || MACCATALYST17_5_OR_GREATER
			if (OperatingSystem.IsIOSVersionAtLeast(17, 5) || OperatingSystem.IsMacCatalystVersionAtLeast(17, 5))
			{
				selection = UISelectionFeedbackGenerator.GetFeedbackGenerator(new UIView());
			}
			else
#endif
			{
				selection = new UISelectionFeedbackGenerator();
			}
			selection.Prepare();
			selection.SelectionChanged();
			selection.Dispose();
		}
	}
}
