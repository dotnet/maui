using System;
using System.Threading.Tasks;
using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Button)]
	public class LayerExtensionsTests : TestBase
	{
		[Fact]
		public Task BackgroundRadiusUsesFirstCurrentlyNamedDirectSublayer() => InvokeOnMainThreadAsync(() =>
		{
			using var view = new UIView();
			using var unrelated = new CALayer();
			using var nested = new CALayer { Name = ViewExtensions.BackgroundLayerName };
			using var first = new CALayer { Name = ViewExtensions.BackgroundLayerName, Bounds = new CGRect(0, 0, 40, 20) };
			using var second = new CALayer { Name = ViewExtensions.BackgroundLayerName, Bounds = new CGRect(0, 0, 60, 30) };
			unrelated.AddSublayer(nested);
			view.Layer.AddSublayer(unrelated);
			view.Layer.AddSublayer(first);
			view.Layer.AddSublayer(second);

			view.UpdateBackgroundLayerCornerRadius(100);
			Assert.Equal(10d, (double)first.CornerRadius);
			Assert.Equal(0d, (double)second.CornerRadius);
			Assert.Equal(0d, (double)nested.CornerRadius);

			first.Name = "Renamed";
			view.UpdateBackgroundLayerCornerRadius(100);
			Assert.Equal(10d, (double)first.CornerRadius);
			Assert.Equal(15d, (double)second.CornerRadius);

			second.RemoveFromSuperLayer();
			using var replacement = new CAGradientLayer { Name = ViewExtensions.BackgroundLayerName, Bounds = new CGRect(0, 0, 80, 40) };
			view.Layer.AddSublayer(replacement);
			view.UpdateBackgroundLayerCornerRadius(100);
			Assert.Equal(20d, (double)replacement.CornerRadius);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task BackgroundRadiusDoesNotAllocateDuringLayerLookup(bool hasNamedLayers) => InvokeOnMainThreadAsync(() =>
		{
			using var view = new UIView();
			using var unrelated = new CALayer { Name = hasNamedLayers ? "OtherLayer" : null };
			using var background = new CALayer { Name = ViewExtensions.BackgroundLayerName, Bounds = new CGRect(0, 0, 40, 20) };
			view.Layer.AddSublayer(unrelated);
			if (hasNamedLayers)
				view.Layer.AddSublayer(background);

			view.UpdateBackgroundLayerCornerRadius(20);
			var minimum = long.MaxValue;
			for (int trial = 0; trial < 5; trial++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 32; i++)
					view.UpdateBackgroundLayerCornerRadius(20);

				minimum = Math.Min(minimum, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			Assert.Equal(0L, minimum);
			if (hasNamedLayers)
				Assert.Equal(10d, (double)background.CornerRadius);
		});
	}
}
