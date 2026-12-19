#if IOS
using Microsoft.Maui.Devices;
using UIKit;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests;

public class DeviceDisplayOrientationTests
{
	[Theory]
	[InlineData(UIDeviceOrientation.FaceUp, UIInterfaceOrientation.Portrait, DisplayOrientation.Portrait, DisplayRotation.Rotation0)]
	[InlineData(UIDeviceOrientation.FaceDown, UIInterfaceOrientation.Portrait, DisplayOrientation.Portrait, DisplayRotation.Rotation0)]
	[InlineData(UIDeviceOrientation.FaceUp, UIInterfaceOrientation.PortraitUpsideDown, DisplayOrientation.Portrait, DisplayRotation.Rotation180)]
	[InlineData(UIDeviceOrientation.FaceDown, UIInterfaceOrientation.PortraitUpsideDown, DisplayOrientation.Portrait, DisplayRotation.Rotation180)]
	[InlineData(UIDeviceOrientation.FaceUp, UIInterfaceOrientation.LandscapeLeft, DisplayOrientation.Landscape, DisplayRotation.Rotation270)]
	[InlineData(UIDeviceOrientation.FaceDown, UIInterfaceOrientation.LandscapeLeft, DisplayOrientation.Landscape, DisplayRotation.Rotation270)]
	[InlineData(UIDeviceOrientation.FaceUp, UIInterfaceOrientation.LandscapeRight, DisplayOrientation.Landscape, DisplayRotation.Rotation90)]
	[InlineData(UIDeviceOrientation.FaceDown, UIInterfaceOrientation.LandscapeRight, DisplayOrientation.Landscape, DisplayRotation.Rotation90)]
	[InlineData(UIDeviceOrientation.Unknown, UIInterfaceOrientation.Portrait, DisplayOrientation.Portrait, DisplayRotation.Rotation0)]
	[InlineData(UIDeviceOrientation.Portrait, UIInterfaceOrientation.LandscapeLeft, DisplayOrientation.Portrait, DisplayRotation.Rotation0)]
	[InlineData(UIDeviceOrientation.LandscapeLeft, UIInterfaceOrientation.Portrait, DisplayOrientation.Landscape, DisplayRotation.Rotation90)]
	[InlineData(UIDeviceOrientation.LandscapeRight, UIInterfaceOrientation.Portrait, DisplayOrientation.Landscape, DisplayRotation.Rotation270)]
	public void FlatDevicesRetainInterfaceOrientation(UIDeviceOrientation sensor, UIInterfaceOrientation screen,
		DisplayOrientation orientation, DisplayRotation rotation)
	{
		Assert.Equal(orientation, DeviceDisplayImplementation.CalculateOrientation(sensor, screen));
		Assert.Equal(rotation, DeviceDisplayImplementation.CalculateRotation(sensor, screen));
	}
}
#endif
