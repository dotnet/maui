namespace Microsoft.Maui.Graphics
{
	static class NativeShapeExtensions
	{
		/// <summary>
		/// Gets the description of a shape that the Java side can build itself, in pixels.
		/// Returns <see cref="NativeShapeKind.None"/> when the shape path must be built in .NET.
		/// </summary>
		internal static NativeShapeKind GetNativeShape(this IShape? shape, float density, out float cornerRadius, out float strokeThickness)
		{
			if (shape is INativeShape nativeShape &&
				nativeShape.TryGetNativeShape(out var kind, out cornerRadius, out strokeThickness))
			{
				cornerRadius *= density;
				strokeThickness *= density;
				return kind;
			}

			cornerRadius = 0;
			strokeThickness = 0;
			return NativeShapeKind.None;
		}
	}
}
