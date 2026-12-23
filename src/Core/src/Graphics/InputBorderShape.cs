namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// A rounded rectangle with an independent radius per corner, used to draw the border and
	/// clip the background of controls that implement <see cref="IInputBorder"/>.
	/// </summary>
	internal sealed class InputBorderShape : IShape
	{
		public InputBorderShape(CornerRadius cornerRadius)
		{
			CornerRadius = cornerRadius;
		}

		public CornerRadius CornerRadius { get; }

		public PathF PathForBounds(Rect bounds)
		{
			var path = new PathF();

			path.AppendRoundedRectangle(
				(float)bounds.X,
				(float)bounds.Y,
				(float)bounds.Width,
				(float)bounds.Height,
				(float)CornerRadius.TopLeft,
				(float)CornerRadius.TopRight,
				(float)CornerRadius.BottomLeft,
				(float)CornerRadius.BottomRight);

			return path;
		}
	}
}
