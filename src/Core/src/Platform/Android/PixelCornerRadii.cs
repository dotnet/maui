using Android.Graphics.Drawables;
using Google.Android.Material.Shape;

namespace Microsoft.Maui.Platform;

/// <summary>Per-corner radii of a button shape, in pixels.</summary>
internal readonly record struct PixelCornerRadii(int TopLeft, int TopRight, int BottomLeft, int BottomRight)
{
	public bool IsUniform =>
		TopLeft == TopRight && TopLeft == BottomLeft && TopLeft == BottomRight;

	public PixelCornerRadii Inset(int amount) =>
		new(TopLeft - amount, TopRight - amount, BottomLeft - amount, BottomRight - amount);

	public PixelCornerRadii ClampTo(int maxRadius) =>
		maxRadius > 0
			? new(System.Math.Min(TopLeft, maxRadius), System.Math.Min(TopRight, maxRadius), System.Math.Min(BottomLeft, maxRadius), System.Math.Min(BottomRight, maxRadius))
			: this;

	/// <summary>The radii in the order <see cref="GradientDrawable.SetCornerRadii"/> expects: an x/y pair for top-left, top-right, bottom-right, then bottom-left.</summary>
	public float[] ToGradientRadii()
	{
		float tl = System.Math.Max(0, TopLeft);
		float tr = System.Math.Max(0, TopRight);
		float br = System.Math.Max(0, BottomRight);
		float bl = System.Math.Max(0, BottomLeft);
		return [tl, tl, tr, tr, br, br, bl, bl];
	}

	/// <summary>Applies the radii to a drawable, using a single radius when all corners match so uniform shapes render exactly as before.</summary>
	public void ApplyTo(GradientDrawable drawable)
	{
		if (IsUniform)
			drawable.SetCornerRadius(TopLeft);
		else
			drawable.SetCornerRadii(ToGradientRadii());
	}

	public ShapeAppearanceModel ApplyTo(ShapeAppearanceModel model) =>
		model
			.ToBuilder()
			.SetTopLeftCorner(CornerFamily.Rounded, TopLeft)
			.SetTopRightCorner(CornerFamily.Rounded, TopRight)
			.SetBottomLeftCorner(CornerFamily.Rounded, BottomLeft)
			.SetBottomRightCorner(CornerFamily.Rounded, BottomRight)
			.Build();
}
