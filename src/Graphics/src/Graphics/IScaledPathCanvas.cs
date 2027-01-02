namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// A canvas that can stroke, fill and clip to a path scaled by the given factors,
	/// so that <see cref="ScalingCanvas"/> doesn't have to create a scaled copy of every path.
	/// </summary>
	internal interface IScaledPathCanvas
	{
		/// <summary>
		/// Gets whether <see cref="ScalingCanvas"/> can use these methods instead of passing scaled copies of paths
		/// to the canvas's <see cref="ICanvas.DrawPath(PathF)"/>, <see cref="ICanvas.FillPath(PathF, WindingMode)"/> and <see cref="ICanvas.ClipPath(PathF, WindingMode)"/>.
		/// </summary>
		bool CanScalePaths { get; }

		void DrawPath(PathF path, float scaleX, float scaleY);

		void FillPath(PathF path, WindingMode windingMode, float scaleX, float scaleY);

		void ClipPath(PathF path, WindingMode windingMode, float scaleX, float scaleY);
	}
}
