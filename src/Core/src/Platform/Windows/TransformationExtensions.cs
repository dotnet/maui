using System;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Platform;

public static class TransformationExtensions
{
	static readonly ConditionalWeakTable<FrameworkElement, PlaneProjection> s_mauiProjections = new();

	public static void UpdateTransformation(this FrameworkElement frameworkElement, IView view)
	{
		double rotationX = view.RotationX;
		double rotationY = view.RotationY;
		double rotation = view.Rotation;
		double translationX = view.TranslationX;
		double translationY = view.TranslationY;
		double scaleX = view.Scale * view.ScaleX;
		double scaleY = view.Scale * view.ScaleY;

		if (rotationX % 360 == 0 && rotationY % 360 == 0 && rotation % 360 == 0 &&
			translationX == 0 && translationY == 0 && scaleX == 1 && scaleY == 1)
		{
			if (!view.IsConnectingHandler())
			{
				frameworkElement.ClearTransformation();
			}
		}
		else
		{
			double anchorX = view.AnchorX;
			double anchorY = view.AnchorY;

			frameworkElement.RenderTransformOrigin = new global::Windows.Foundation.Point(anchorX, anchorY);
			frameworkElement.RenderTransform = new ScaleTransform { ScaleX = scaleX, ScaleY = scaleY };

			// PlaneProjection removes touch and scrollwheel functionality on scrollable views such
			// as ScrollView, ListView, and TableView. If neither RotationX or RotationY are set
			// (i.e. their absolute value is 0), a CompositeTransform is instead used to allow for
			// rotation of the control on a 2D plane, and the other values are set. Otherwise, the
			// rotation values are set, but the aforementioned functionality will be lost.
			if (Math.Abs(rotationX) != 0 || Math.Abs(rotationY) != 0)
			{
				if (double.IsNaN(rotationX) || double.IsNaN(rotationY) || double.IsNaN(rotation))
				{
					return;
				}
				var projection = new PlaneProjection
				{
					CenterOfRotationX = anchorX,
					CenterOfRotationY = anchorY,
					GlobalOffsetX = translationX,
					GlobalOffsetY = translationY,
					RotationX = -rotationX,
					RotationY = -rotationY,
					RotationZ = -rotation
				};
				s_mauiProjections.AddOrUpdate(frameworkElement, projection);
				frameworkElement.Projection = projection;
			}
			else
			{
				if (s_mauiProjections.TryGetValue(frameworkElement, out var projection))
				{
					s_mauiProjections.Remove(frameworkElement);
					if (ReferenceEquals(frameworkElement.Projection, projection))
						frameworkElement.ClearValue(UIElement.ProjectionProperty);
				}

				frameworkElement.RenderTransform = new CompositeTransform
				{
					Rotation = rotation,
					ScaleX = scaleX,
					ScaleY = scaleY,
					TranslateX = translationX,
					TranslateY = translationY
				};
			}
		}
	}

	internal static void ClearTransformation(this FrameworkElement frameworkElement)
	{
		s_mauiProjections.Remove(frameworkElement);
		frameworkElement.Projection = null;
		frameworkElement.RenderTransform = null;
	}
}