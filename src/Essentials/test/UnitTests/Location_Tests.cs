using System;
using Microsoft.Maui.Devices.Sensors;
using Xunit;

namespace Tests
{
	public class Location_Tests
	{
		[Fact]
		public void CopyConstructorPreservesFixTimestamp()
		{
			var original = new Location(23, 45, DateTimeOffset.UnixEpoch);

			var copy = new Location(original);

			Assert.Equal(original.Timestamp, copy.Timestamp);
		}
	}
}
