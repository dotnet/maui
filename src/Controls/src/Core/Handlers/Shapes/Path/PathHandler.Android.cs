#nullable disable
using Microsoft.Maui.Controls.Shapes;

namespace Microsoft.Maui.Controls.Handlers
{
	public partial class PathHandler
	{
		public static void MapShape(IShapeViewHandler handler, Path path) => UpdatePathDrawable(handler, path);

		public static void MapData(IShapeViewHandler handler, Path path) => UpdatePathDrawable(handler, path);

		public static void MapRenderTransform(IShapeViewHandler handler, Path path) => UpdateRenderTransform(handler, path);
	}
}