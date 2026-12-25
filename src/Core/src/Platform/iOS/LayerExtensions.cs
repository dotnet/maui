using System;
using CoreAnimation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class LayerExtensions
	{
		public static void InsertBackgroundLayer(this UIView control, CALayer backgroundLayer, int index = -1)
		{
			control.RemoveBackgroundLayer();

			if (backgroundLayer != null)
			{
				var layer = control.Layer;

				// Ensure the background layer always renders behind subview layers,
				// even if UIKit reorganizes the sublayer array during layout passes.
				// Setting ZPosition before insertion is safe — it's a property on the
				// layer object and only takes effect once added to the sublayer hierarchy.
				backgroundLayer.ZPosition = -1;

				if (index > -1)
					layer.InsertSublayer(backgroundLayer, index);
				else
					layer.AddSublayer(backgroundLayer);

				(backgroundLayer as IAutoSizableCALayer)?.AutoSizeToSuperLayer();
			}
		}

		/// <summary>Whether the view hosts a background layer created by MAUI, such as a gradient.</summary>
		internal static bool HasBackgroundLayer(this UIView control)
		{
			var layer = control.Layer;
			if (layer is null)
				return false;

			if (layer.Name == ViewExtensions.BackgroundLayerName)
				return true;

			var sublayers = layer.Sublayers;
			return sublayers is not null && Array.Exists(sublayers, static subLayer => subLayer.Name == ViewExtensions.BackgroundLayerName);
		}

		public static void RemoveBackgroundLayer(this UIView control)
		{
			var layer = control.Layer;

			if (layer == null)
				return;

			if (layer.Name == ViewExtensions.BackgroundLayerName)
			{
				layer.RemoveFromSuperLayer();
				return;
			}

			var sublayers = layer.Sublayers;
			if (sublayers is null || sublayers.Length == 0)
				return;

			foreach (var subLayer in sublayers)
			{
				if (subLayer.Name == ViewExtensions.BackgroundLayerName)
				{
					subLayer.RemoveFromSuperLayer();
					if (control is MauiImageButton imageButton)
						imageButton.SetBackgroundLayer(null);
					break;
				}
			}
		}
	}
}