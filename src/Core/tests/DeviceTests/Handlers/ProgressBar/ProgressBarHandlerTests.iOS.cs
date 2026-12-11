using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ProgressBarHandlerTests
	{
		UIProgressView GetNativeProgressBar(ProgressBarHandler progressBarHandler) =>
			progressBarHandler.PlatformView;

		double GetNativeProgress(ProgressBarHandler progressBarHandler) =>
			GetNativeProgressBar(progressBarHandler).Progress;

		[Fact, Category(TestCategory.FlowDirection)]
		public async Task FlowDirectionMatchesNearestExplicitAncestor()
		{
			var outerLayout = new LayoutStub { FlowDirection = FlowDirection.RightToLeft };
			var innerLayout = new LayoutStub { FlowDirection = FlowDirection.MatchParent };
			var progressBar = new ProgressBarStub { FlowDirection = FlowDirection.MatchParent };

			outerLayout.Add(innerLayout);
			innerLayout.Parent = outerLayout;
			innerLayout.Add(progressBar);
			progressBar.Parent = innerLayout;

			var semanticContentAttribute = await GetValueAsync(progressBar,
				handler => GetNativeProgressBar(handler).SemanticContentAttribute);

			Assert.Equal(UISemanticContentAttribute.ForceRightToLeft, semanticContentAttribute);
		}

		async Task ValidateNativeProgressColor(IProgress progressBar, Color color, Action action = null)
		{
			var expected = await GetValueAsync(progressBar, handler =>
			{
				var native = GetNativeProgressBar(handler);
				action?.Invoke();
				return native.ProgressTintColor.ToColor();
			});
			Assert.Equal(expected, color);
		}
	}
}