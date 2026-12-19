using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Devices;
using Xunit;
#if ANDROID
using FeedbackConstants = global::Android.Views.FeedbackConstants;
#endif

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("HapticFeedback")]
	public class HapticFeedback_Tests
	{
		public static IEnumerable<object[]> AllTypes =>
			Enum.GetValues<HapticFeedbackType>().Select(type => new object[] { type });

		[Theory]
		[MemberData(nameof(AllTypes))]
		public Task Perform(HapticFeedbackType type) => Utils.OnMainThread(() => HapticFeedback.Perform(type));

#if ANDROID
		[Theory]
		[InlineData(HapticFeedbackType.Click, FeedbackConstants.ContextClick)]
		[InlineData(HapticFeedbackType.LongPress, FeedbackConstants.LongPress)]
		[InlineData(HapticFeedbackType.Warning, FeedbackConstants.LongPress)]
		[InlineData(HapticFeedbackType.LightImpact, FeedbackConstants.ContextClick)]
		[InlineData(HapticFeedbackType.MediumImpact, FeedbackConstants.VirtualKey)]
		[InlineData(HapticFeedbackType.HeavyImpact, FeedbackConstants.LongPress)]
		[InlineData(HapticFeedbackType.SoftImpact, FeedbackConstants.ContextClick)]
		[InlineData(HapticFeedbackType.RigidImpact, FeedbackConstants.VirtualKey)]
		public void MapsToFeedbackConstant(HapticFeedbackType type, FeedbackConstants expected) =>
			Assert.Equal(expected, HapticFeedbackImplementation.ConvertType(type));

		[Fact]
		public void MapsVersionedTypesToFeedbackConstants()
		{
			Assert.Equal(OperatingSystem.IsAndroidVersionAtLeast(34) ? FeedbackConstants.SegmentTick : FeedbackConstants.ContextClick,
				HapticFeedbackImplementation.ConvertType(HapticFeedbackType.Selection));
			Assert.Equal(OperatingSystem.IsAndroidVersionAtLeast(30) ? FeedbackConstants.Confirm : FeedbackConstants.VirtualKey,
				HapticFeedbackImplementation.ConvertType(HapticFeedbackType.Success));
			Assert.Equal(OperatingSystem.IsAndroidVersionAtLeast(30) ? FeedbackConstants.Reject : FeedbackConstants.LongPress,
				HapticFeedbackImplementation.ConvertType(HapticFeedbackType.Error));
		}
#endif

#if IOS || MACCATALYST
		[Fact]
		public void IsNotSupportedWithoutHapticHardware()
		{
			// Simulators, iPads and Macs have no Taptic Engine.
			if (DeviceInfo.DeviceType == DeviceType.Virtual
				|| DeviceInfo.Platform == DevicePlatform.MacCatalyst
				|| DeviceInfo.Idiom == DeviceIdiom.Tablet)
			{
				Assert.False(HapticFeedback.IsSupported);
			}
		}
#endif
	}
}
