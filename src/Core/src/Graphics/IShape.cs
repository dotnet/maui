namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// Provides a base definition class for shape elements, such as
	/// Ellipse, Polygon, or Rectangle.
	/// </summary>
	public interface IShape
	{
		PathF PathForBounds(Rect bounds);
	}

	internal interface IRoundRectangle : IShape
	{
		PathF InnerPathForBounds(Rect bounds, float strokeThickness, bool includeShapeStroke);
		PathF InnerPath();
	}

	internal interface IShapeWithStroke : IShape
	{
		PathF PathForBounds(Rect bounds, bool includeStroke);
	}

	/// <summary>
	/// A shape that can return the same path for repeated draws with the same bounds.
	/// <see cref="IShape.PathForBounds(Rect)"/> keeps returning a new path, which callers may change.
	/// </summary>
	internal interface IShapeWithReusablePath : IShape
	{
		/// <summary>
		/// Gets the path for <paramref name="bounds"/>, which can be the path an earlier call returned.
		/// Callers must not change it.
		/// </summary>
		PathF GetReusablePathForBounds(Rect bounds);
	}

	/// <summary>
	/// Provides a version for the <see cref="IShape"/> so that every time something
	/// changes in the shape definition the <see cref="Version"/> is increased by 1.
	/// </summary>
	/// <remarks>
	/// This is especially useful in handler's mappers to improve the performance
	/// by avoiding useless calls to platform when nothing has changed.
	/// </remarks>
	internal interface IVersionedShape : IShape
	{
		int Version { get; }
	}

	/// <summary>
	/// Kinds of simple shapes whose path a platform can build itself, without calling back into .NET.
	/// </summary>
	internal enum NativeShapeKind
	{
		None = 0,
		Rectangle = 1,
		RoundRectangle = 2,
		Ellipse = 3,
	}

	/// <summary>
	/// A shape whose path for given bounds is fully described by a <see cref="NativeShapeKind"/>,
	/// a uniform corner radius and its own stroke thickness, all in device-independent units.
	/// </summary>
	internal interface INativeShape : IShape
	{
		/// <summary>
		/// Gets the native description, or returns <see langword="false"/> if the current
		/// shape configuration cannot be represented by a simple native shape.
		/// </summary>
		bool TryGetNativeShape(out NativeShapeKind kind, out float cornerRadius, out float strokeThickness);
	}

}