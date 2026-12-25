using UwpGridUnitType = Microsoft.UI.Xaml.GridUnitType;
using WCornerRadius = Microsoft.UI.Xaml.CornerRadius;
using WGridLength = Microsoft.UI.Xaml.GridLength;
using WThickness = Microsoft.UI.Xaml.Thickness;

namespace Microsoft.Maui.Platform
{
	internal static class WinUIHelpers
	{
		public static WThickness CreateThickness(double left, double top, double right, double bottom)
		{
			return new WThickness
			{
				Left = left,
				Top = top,
				Right = right,
				Bottom = bottom
			};
		}

		public static WThickness CreateThickness(double all)
		{
			return new WThickness
			{
				Left = all,
				Top = all,
				Right = all,
				Bottom = all
			};
		}
		public static WCornerRadius CreateCornerRadius(double left, double top, double right, double bottom)
		{
			return new WCornerRadius
			{
				TopLeft = left,
				TopRight = top,
				BottomRight = right,
				BottomLeft = bottom
			};
		}

		public static WCornerRadius CreateCornerRadius(double all)
		{
			if (all <= 0)
				return new WCornerRadius();

			return new WCornerRadius
			{
				TopLeft = all,
				TopRight = all,
				BottomRight = all,
				BottomLeft = all
			};
		}

		/// <summary>
		/// Converts a per-corner radius, taking each unset (negative) corner from <paramref name="defaultRadius"/>.
		/// </summary>
		internal static WCornerRadius CreateCornerRadius(CornerRadius radius, WCornerRadius defaultRadius)
		{
			return new WCornerRadius
			{
				TopLeft = radius.TopLeft < 0 ? defaultRadius.TopLeft : radius.TopLeft,
				TopRight = radius.TopRight < 0 ? defaultRadius.TopRight : radius.TopRight,
				BottomRight = radius.BottomRight < 0 ? defaultRadius.BottomRight : radius.BottomRight,
				BottomLeft = radius.BottomLeft < 0 ? defaultRadius.BottomLeft : radius.BottomLeft
			};
		}

		public static WGridLength CreateGridLength(int v, UwpGridUnitType auto)
		{
			return new WGridLength(v, auto);
		}
	}
}