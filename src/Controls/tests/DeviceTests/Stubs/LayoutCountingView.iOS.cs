using CoreGraphics;
using UIKit;

namespace Microsoft.Maui.DeviceTests.Stubs
{
	sealed class LayoutCountingView : UIView
	{
		public LayoutCountingView() : base(new CGRect(0, 0, 1, 1))
		{
		}

		public int LayoutCount { get; private set; }

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();
			LayoutCount++;
		}
	}
}
