using System;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class ProgressBarHandler : ViewHandler<IProgress, UIProgressView>
	{
		protected override UIProgressView CreatePlatformView()
		{
			return new UIProgressView(UIProgressViewStyle.Default);
		}

		public static void MapProgress(IProgressBarHandler handler, IProgress progress)
		{
			handler.PlatformView?.UpdateProgress(progress);
		}

		public static void MapProgressColor(IProgressBarHandler handler, IProgress progress)
		{
			handler.PlatformView?.UpdateProgressColor(progress);
		}

		internal static void MapFlowDirection(IProgressBarHandler handler, IProgress progress)
		{
			var progressbar = handler.PlatformView;
			if (progressbar is null)
			{
				return;
			}

			UISemanticContentAttribute contentAttribute = GetSemanticContentAttribute(progress);
			progressbar.SemanticContentAttribute = contentAttribute;

			// On iOS 26, UIProgressView no longer applies the SemanticContentAttribute to its internal subviews, so update
			// each subview explicitly to keep flow direction consistent.
			if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
			{
				foreach (var subview in progressbar.Subviews)
				{
					subview.SemanticContentAttribute = contentAttribute;
				}
			}
		}

		static UISemanticContentAttribute GetSemanticContentAttribute(IProgress progress)
		{
			return progress.FlowDirection switch
			{
				FlowDirection.RightToLeft => UISemanticContentAttribute.ForceRightToLeft,
				FlowDirection.LeftToRight => UISemanticContentAttribute.ForceLeftToRight,
				_ => GetParentSemanticContentAttribute(progress)
			};
		}

		static UISemanticContentAttribute GetParentSemanticContentAttribute(IProgress progress)
		{
			var parent = (progress as IView)?.Parent;
			while (parent is IView parentView)
			{
				switch (parentView.FlowDirection)
				{
					case FlowDirection.LeftToRight:
						return UISemanticContentAttribute.ForceLeftToRight;
					case FlowDirection.RightToLeft:
						return UISemanticContentAttribute.ForceRightToLeft;
				}

				parent = parentView.Parent;
			}

			return UISemanticContentAttribute.Unspecified;
		}
	}
}