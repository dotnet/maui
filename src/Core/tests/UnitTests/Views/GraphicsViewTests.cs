using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	public class GraphicsViewTests
	{
		[Fact]
		public void ExistingImplementationDoesNotNeedToImplementMirroring()
		{
			IGraphicsView view = new LegacyGraphicsView();

			Assert.False(view.MirrorContentForRtl);
		}

		sealed class LegacyGraphicsView : ViewStub, IGraphicsView
		{
			public IDrawable Drawable => null;
			public void Invalidate() { }
			public void StartHoverInteraction(PointF[] points) { }
			public void MoveHoverInteraction(PointF[] points) { }
			public void EndHoverInteraction() { }
			public void StartInteraction(PointF[] points) { }
			public void DragInteraction(PointF[] points) { }
			public void EndInteraction(PointF[] points, bool isInsideBounds) { }
			public void CancelInteraction() { }
		}
	}
}
